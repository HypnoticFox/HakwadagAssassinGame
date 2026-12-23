import { ref } from 'vue'

import { api } from '@/api/client'
import {
  getExistingSubscription,
  hasPushSubscription,
  readNotificationPermission,
} from '@/composables/pushProbe'
import { useAuthStore } from '@/stores'

const VAPID_PUBLIC_KEY = import.meta.env.VITE_VAPID_PUBLIC_KEY as string | undefined

/** Don't let a missing service worker hang the notification flow forever. */
export const SERVICE_WORKER_READY_TIMEOUT_MS = 10_000

const SERVICE_WORKER_READY_TIMEOUT_ERROR =
  "Could not connect to the app's service worker. Please reload and try again."

async function waitForServiceWorkerReady(
  timeoutMs: number,
): Promise<ServiceWorkerRegistration | null> {
  let timer: ReturnType<typeof setTimeout> | undefined
  try {
    return await Promise.race([
      navigator.serviceWorker.ready,
      new Promise<null>((resolve) => {
        timer = setTimeout(() => resolve(null), timeoutMs)
      }),
    ])
  } finally {
    if (timer !== undefined) clearTimeout(timer)
  }
}

function urlBase64ToUint8Array(base64String: string): ArrayBuffer {
  const padding = '='.repeat((4 - (base64String.length % 4)) % 4)
  const base64 = (base64String + padding).replace(/-/g, '+').replace(/_/g, '/')
  const rawData = window.atob(base64)
  const outputArray = new Uint8Array(rawData.length)
  for (let i = 0; i < rawData.length; ++i) {
    outputArray[i] = rawData.charCodeAt(i)
  }
  return outputArray.buffer
}

export function usePushNotifications() {
  const authStore = useAuthStore()
  const isSupported = ref('serviceWorker' in navigator && 'PushManager' in window)
  const permission = ref<NotificationPermission>(readNotificationPermission())
  const isSubscribed = ref(false)
  const error = ref<string | null>(null)

  async function sendSubscriptionToServer(subscription: PushSubscription) {
    await api.subscribePush(subscription)
    isSubscribed.value = true
  }

  /** Reflects a permission and subscription that outlived this page load. */
  async function probe() {
    permission.value = readNotificationPermission()
    isSubscribed.value = await hasPushSubscription()
  }

  if (isSupported.value) {
    void probe()
  }

  async function requestPermission() {
    if (!isSupported.value) {
      error.value = 'Push notifications are not supported on this device.'
      return false
    }

    try {
      const result = await Notification.requestPermission()
      permission.value = result
      return result === 'granted'
    } catch (err) {
      if (err instanceof Error) {
        error.value = err.message
      }
      return false
    }
  }

  async function registerSubscription() {
    if (!isSupported.value) {
      error.value = 'Push notifications are not supported on this device.'
      return false
    }

    const granted = await requestPermission()
    if (!granted) {
      error.value = 'Permission to send notifications was denied.'
      return false
    }

    try {
      const registration = await waitForServiceWorkerReady(SERVICE_WORKER_READY_TIMEOUT_MS)
      if (!registration) {
        error.value = SERVICE_WORKER_READY_TIMEOUT_ERROR
        return false
      }
      let publicKey = VAPID_PUBLIC_KEY
      if (!publicKey) {
        try {
          publicKey = await api.getVapidPublicKey()
        } catch {
          error.value = 'Could not retrieve push configuration from the server.'
          return false
        }
      }

      if (!publicKey) {
        error.value = 'Push configuration is missing.'
        return false
      }

      const subscription = await registration.pushManager.subscribe({
        userVisibleOnly: true,
        applicationServerKey: urlBase64ToUint8Array(publicKey),
      })

      await sendSubscriptionToServer(subscription)
      return true
    } catch (err) {
      if (err instanceof Error) {
        error.value = err.message
      }
      return false
    }
  }

  /**
   * A browser push subscription is device-level, while the server maps it to
   * a player. After login or an account switch, re-register an existing
   * subscription under the newly authenticated account.
   */
  async function syncSubscriptionAfterLogin(): Promise<void> {
    if (!isSupported.value || !authStore.isAuthenticated) return
    const subscription = await getExistingSubscription()
    if (!subscription) return
    try {
      await sendSubscriptionToServer(subscription)
    } catch (err) {
      error.value =
        err instanceof Error ? err.message : 'Could not register push notifications.'
    }
  }

  /**
   * Best-effort removal of the server-side registration on logout. The browser
   * subscription stays intact so the next account on this device can reuse it.
   */
  async function detachSubscription(): Promise<void> {
    const subscription = await getExistingSubscription()
    if (!subscription) return
    try {
      await api.unsubscribePush(subscription.endpoint)
    } catch {
      // Logout must never fail because push cleanup did.
    }
  }

  return {
    isSupported,
    permission,
    isSubscribed,
    error,
    requestPermission,
    registerSubscription,
    syncSubscriptionAfterLogin,
    detachSubscription,
  }
}
