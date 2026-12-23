/** Reads the browser's notification permission, or a safe fallback without support. */
export function readNotificationPermission(): NotificationPermission {
  if (typeof Notification === 'undefined') return 'denied'
  return Notification.permission
}

/**
 * A subscription can outlive a permission that was reset (and the page load),
 * so look for one in the service worker registration.
 */
export async function getExistingSubscription(): Promise<PushSubscription | null> {
  try {
    if (typeof navigator.serviceWorker?.getRegistration !== 'function') return null
    const registration = await navigator.serviceWorker.getRegistration()
    if (!registration) return null
    return await registration.pushManager.getSubscription()
  } catch {
    return null
  }
}

export async function hasPushSubscription(): Promise<boolean> {
  return Boolean(await getExistingSubscription())
}
