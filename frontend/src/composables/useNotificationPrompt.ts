import { computed, ref, watch } from 'vue'

import { useInstallPrompt } from '@/composables/useInstallPrompt'
import { hasPushSubscription, readNotificationPermission } from '@/composables/pushProbe'
import { usePushNotifications } from '@/composables/usePushNotifications'
import { useAuthStore } from '@/stores'

/** localStorage key holding the moment the user dismissed the prompt. */
export const DISMISS_STORAGE_KEY = 'hakwadag_notification_prompt_dismissed_at'

/** Ask again three days after a dismissal: long enough not to nag, short enough for the next game. */
export const DISMISS_TTL_MS = 3 * 24 * 60 * 60 * 1000

/** Leave a beat after the install popup before asking the next question. */
export const SHOW_DELAY_MS = 1500

export type NotificationPromptOutcome = 'enabled' | 'denied' | 'failed'

function isDismissalActive(): boolean {
  const stored = localStorage.getItem(DISMISS_STORAGE_KEY)
  if (!stored) return false
  const dismissedAt = Number(stored)
  if (!Number.isFinite(dismissedAt)) return false
  return Date.now() - dismissedAt < DISMISS_TTL_MS
}

function isSupported(): boolean {
  return (
    typeof window !== 'undefined' &&
    'Notification' in window &&
    'serviceWorker' in navigator &&
    'PushManager' in window
  )
}

/**
 * Browsers refuse `Notification.requestPermission()` without a recent user
 * gesture, so the OS dialog cannot fire on load. This prompt is that gesture.
 * It only appears while the app is running in standalone mode, so permission
 * is requested from the installed app rather than its browser tab.
 */
export function useNotificationPrompt() {
  const authStore = useAuthStore()
  const installPrompt = useInstallPrompt()
  const push = usePushNotifications()

  const supported = isSupported()
  const permission = ref<NotificationPermission>(readNotificationPermission())
  const isSubscribed = ref(false)
  const isDismissed = ref(isDismissalActive())
  const isChecked = ref(false)
  const isDelayElapsed = ref(false)
  let delayTimer: ReturnType<typeof setTimeout> | undefined

  const isEligible = computed(
    () =>
      authStore.isAuthenticated &&
      supported &&
      // Request permission from the installed app, not its browser tab.
      installPrompt.isStandalone.value &&
      // A granted or denied permission is already the user's answer.
      permission.value === 'default' &&
      !isSubscribed.value &&
      !isDismissed.value &&
      isChecked.value &&
      // One ask at a time: let any install popup settle first.
      !installPrompt.isPending.value,
  )

  watch(
    isEligible,
    (eligible) => {
      if (delayTimer) {
        clearTimeout(delayTimer)
        delayTimer = undefined
      }
      isDelayElapsed.value = false
      if (!eligible) return
      delayTimer = setTimeout(() => {
        isDelayElapsed.value = true
      }, SHOW_DELAY_MS)
    },
    { immediate: true },
  )

  const isVisible = computed(() => isEligible.value && isDelayElapsed.value)

  /** Reads the browser state once the app is open. */
  async function check() {
    permission.value = readNotificationPermission()
    isSubscribed.value = await hasPushSubscription()
    isChecked.value = true
  }

  /** Call from a tap: without a user gesture the browser denies the request. */
  async function enable(): Promise<NotificationPromptOutcome> {
    const granted = await push.registerSubscription()
    permission.value = readNotificationPermission()
    if (granted) {
      isSubscribed.value = true
      return 'enabled'
    }
    return permission.value === 'denied' ? 'denied' : 'failed'
  }

  function dismiss() {
    isDismissed.value = true
    localStorage.setItem(DISMISS_STORAGE_KEY, String(Date.now()))
  }

  return {
    isVisible,
    check,
    enable,
    dismiss,
    push,
  }
}
