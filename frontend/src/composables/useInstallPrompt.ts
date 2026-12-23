import { computed, ref, watch } from 'vue'

import { useAuthStore } from '@/stores'

export type InstallOutcome = 'accepted' | 'dismissed'

interface InstallChoice {
  outcome: InstallOutcome
  platform?: string
}

/**
 * `beforeinstallprompt` is not part of TypeScript's DOM lib, so describe the
 * parts we use. `prompt()` resolves with the choice in current browsers and
 * with `undefined` in older ones, which is why `userChoice` is preferred.
 */
interface BeforeInstallPromptEvent extends Event {
  readonly platforms?: string[]
  readonly userChoice?: Promise<InstallChoice>
  prompt(): Promise<InstallChoice | undefined>
}

/** localStorage key holding the moment the user dismissed the popup. */
export const DISMISS_STORAGE_KEY = 'hakwadag_install_prompt_dismissed_at'

/** Ask again a week after a dismissal, so a single "not now" is not permanent. */
const DISMISS_TTL_MS = 7 * 24 * 60 * 60 * 1000

/** Wait a few seconds after login so the popup does not slam the user. */
export const SHOW_DELAY_MS = 3000

function isDismissalActive(): boolean {
  const stored = localStorage.getItem(DISMISS_STORAGE_KEY)
  if (!stored) return false
  const dismissedAt = Number(stored)
  if (!Number.isFinite(dismissedAt)) return false
  return Date.now() - dismissedAt < DISMISS_TTL_MS
}

function matchesMedia(query: string): boolean {
  return typeof window.matchMedia === 'function' && window.matchMedia(query).matches
}

function isMobileDevice(): boolean {
  return (
    matchesMedia('(pointer: coarse)') ||
    /Android|iPhone|iPad|iPod|Mobile/i.test(navigator.userAgent)
  )
}

function isRunningInstalled(): boolean {
  const iosStandalone = (navigator as Navigator & { standalone?: boolean }).standalone === true
  return matchesMedia('(display-mode: standalone)') || iosStandalone
}

/** iOS Safari never fires `beforeinstallprompt`, so it needs manual instructions. */
function isIosSafari(): boolean {
  const userAgent = navigator.userAgent
  const isIos =
    /iPad|iPhone|iPod/.test(userAgent) ||
    // iPadOS reports itself as a Mac, but with a touch screen.
    (navigator.platform === 'MacIntel' && navigator.maxTouchPoints > 1)
  const isSafari =
    /Safari/.test(userAgent) && !/CriOS|FxiOS|EdgiOS|Chrome|Chromium|Android/.test(userAgent)
  return isIos && isSafari
}

// Module-level state: the popup is only mounted for logged-in users, while
// `beforeinstallprompt` can already fire while the login screen is showing.
let deferredPrompt: BeforeInstallPromptEvent | null = null
const canInstall = ref(false)
const isInstalled = ref(false)
const isDismissed = ref(isDismissalActive())
const isDelayElapsed = ref(false)
let delayTimer: ReturnType<typeof setTimeout> | undefined

function handleBeforeInstallPrompt(event: Event) {
  // Suppress the browser's own install UI; we trigger the prompt from our popup.
  event.preventDefault()
  deferredPrompt = event as BeforeInstallPromptEvent
  canInstall.value = true
}

function handleAppInstalled() {
  deferredPrompt = null
  canInstall.value = false
  isInstalled.value = true
}

if (typeof window !== 'undefined') {
  window.addEventListener('beforeinstallprompt', handleBeforeInstallPrompt)
  window.addEventListener('appinstalled', handleAppInstalled)
}

export function useInstallPrompt() {
  const authStore = useAuthStore()
  const isMobile = isMobileDevice()
  const isStandalone = isRunningInstalled()
  const isIos = isIosSafari()

  const isVisible = computed(
    () =>
      authStore.isAuthenticated &&
      isMobile &&
      !isStandalone &&
      !isInstalled.value &&
      !isDismissed.value &&
      isDelayElapsed.value &&
      // Either the browser offered its install prompt, or we guide iOS users by hand.
      (canInstall.value || isIos),
  )

  watch(
    () => authStore.isAuthenticated,
    (isAuthenticated) => {
      if (!isAuthenticated) return
      isDelayElapsed.value = false
      if (delayTimer) clearTimeout(delayTimer)
      delayTimer = setTimeout(() => {
        isDelayElapsed.value = true
      }, SHOW_DELAY_MS)
    },
    { immediate: true },
  )

  async function install(): Promise<InstallOutcome | null> {
    const promptEvent = deferredPrompt
    if (!promptEvent) return null

    // A captured event can only be prompted once, so drop it before prompting.
    deferredPrompt = null
    canInstall.value = false

    const promptResult = await promptEvent.prompt()
    const choice = promptEvent.userChoice ? await promptEvent.userChoice : promptResult
    const outcome = choice?.outcome ?? null

    if (outcome === 'accepted') {
      isInstalled.value = true
    } else {
      dismiss()
    }

    return outcome
  }

  function dismiss() {
    isDismissed.value = true
    localStorage.setItem(DISMISS_STORAGE_KEY, String(Date.now()))
  }

  return {
    isVisible,
    canInstall,
    isIos,
    install,
    dismiss,
  }
}
