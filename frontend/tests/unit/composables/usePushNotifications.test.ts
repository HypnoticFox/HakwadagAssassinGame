import { describe, it, expect, beforeEach, vi } from 'vitest'
import { flushPromises } from '@vue/test-utils'
import { api } from '@/api/client'

const { authState } = vi.hoisted(() => ({
  authState: { isAuthenticated: true },
}))

vi.mock('@/api/client', () => ({
  api: {
    getVapidPublicKey: vi.fn(),
    subscribePush: vi.fn(),
    unsubscribePush: vi.fn(),
  },
}))

vi.mock('@/stores', () => ({
  useAuthStore: () => authState,
}))

beforeEach(() => {
  vi.clearAllMocks()
  vi.resetModules()
  authState.isAuthenticated = true
})

async function loadUsePushNotifications() {
  // Use dynamic import so the module-level import.meta.env is fresh
  const mod = await import('@/composables/usePushNotifications')
  return mod.usePushNotifications
}

function setupBrowserMocks() {
  vi.stubGlobal('navigator', {
    serviceWorker: {
      ready: Promise.resolve({
        pushManager: {
          subscribe: vi.fn().mockResolvedValue({
            endpoint: 'https://example.com/push',
            toJSON: () => ({
              endpoint: 'https://example.com/push',
              keys: { p256dh: 'key1', auth: 'auth1' },
            }),
          }),
        },
      }),
    },
  })

  vi.stubGlobal('Notification', {
    requestPermission: vi.fn().mockResolvedValue('granted'),
    permission: 'granted',
  })

  vi.stubGlobal('window', {
    ...window,
    atob: (str: string) => Buffer.from(str, 'base64').toString('binary'),
    PushManager: {},
  })
}

// Test urlBase64ToUint8Array indirectly via registerSubscription
describe('urlBase64ToUint8Array', () => {
  it('is used internally by registerSubscription', async () => {
    setupBrowserMocks()

    vi.stubGlobal('window', {
      ...window,
      atob: (str: string) => Buffer.from(str, 'base64').toString('binary'),
    })

    // Set VAPID key via env
    await vi.stubEnv('VITE_VAPID_PUBLIC_KEY', 'dGVzdC12YXBpZC1rZXk')

    vi.mocked(api.subscribePush).mockResolvedValue(undefined)

    const usePushNotifications = await loadUsePushNotifications()
    const { registerSubscription, isSubscribed, error } = usePushNotifications()
    const result = await registerSubscription()

    expect(result).toBe(true)
    expect(isSubscribed.value).toBe(true)
    expect(error.value).toBeNull()
  })
})

describe('usePushNotifications', () => {
  describe('isSupported', () => {
    it('returns true when serviceWorker and PushManager are available', async () => {
      vi.stubGlobal('navigator', { serviceWorker: {} })
      vi.stubGlobal('window', { ...window, PushManager: {} })
      const usePushNotifications = await loadUsePushNotifications()
      const { isSupported } = usePushNotifications()
      expect(isSupported.value).toBe(true)
    })

    it('returns false when serviceWorker is missing', async () => {
      vi.stubGlobal('navigator', {})
      vi.stubGlobal('window', { ...window, PushManager: {} })
      const usePushNotifications = await loadUsePushNotifications()
      const { isSupported } = usePushNotifications()
      expect(isSupported.value).toBe(false)
    })

    it('returns false when PushManager is missing', async () => {
      vi.stubGlobal('navigator', { serviceWorker: {} })
      const win = { ...window }
      delete (win as any).PushManager
      vi.stubGlobal('window', win)
      const usePushNotifications = await loadUsePushNotifications()
      const { isSupported } = usePushNotifications()
      expect(isSupported.value).toBe(false)
    })
  })

  describe('requestPermission', () => {
    it('returns true when permission is granted', async () => {
      setupBrowserMocks()
      const usePushNotifications = await loadUsePushNotifications()
      const { requestPermission, permission } = usePushNotifications()

      const result = await requestPermission()

      expect(result).toBe(true)
      expect(permission.value).toBe('granted')
    })

    it('returns false when permission is denied', async () => {
      vi.stubGlobal('navigator', { serviceWorker: {} })
      vi.stubGlobal('Notification', {
        requestPermission: vi.fn().mockResolvedValue('denied'),
        permission: 'default',
      })
      const usePushNotifications = await loadUsePushNotifications()
      const { requestPermission, permission } = usePushNotifications()

      const result = await requestPermission()

      expect(result).toBe(false)
      expect(permission.value).toBe('denied')
    })

    it('returns false when not supported', async () => {
      vi.stubGlobal('navigator', {})
      const usePushNotifications = await loadUsePushNotifications()
      const { requestPermission, error } = usePushNotifications()

      const result = await requestPermission()

      expect(result).toBe(false)
      expect(error.value).toBe('Push notifications are not supported on this device.')
    })

    it('catches errors from Notification.requestPermission', async () => {
      vi.stubGlobal('navigator', { serviceWorker: {} })
      vi.stubGlobal('Notification', {
        requestPermission: vi.fn().mockRejectedValue(new Error('Permission error')),
        permission: 'default',
      })
      const usePushNotifications = await loadUsePushNotifications()
      const { requestPermission, error } = usePushNotifications()

      const result = await requestPermission()

      expect(result).toBe(false)
      expect(error.value).toBe('Permission error')
    })
  })

  describe('registerSubscription', () => {
    it('registers subscription successfully', async () => {
      setupBrowserMocks()

      await vi.stubEnv('VITE_VAPID_PUBLIC_KEY', 'dGVzdC12YXBpZC1rZXk')

      vi.mocked(api.subscribePush).mockResolvedValue(undefined)

      const usePushNotifications = await loadUsePushNotifications()
      const { registerSubscription, isSubscribed, error } = usePushNotifications()
      const result = await registerSubscription()

      expect(result).toBe(true)
      expect(isSubscribed.value).toBe(true)
      expect(error.value).toBeNull()
    })

    it('fetches VAPID key from server when not in env', async () => {
      setupBrowserMocks()

      // Empty env key so it fetches from server
      await vi.stubEnv('VITE_VAPID_PUBLIC_KEY', '')

      vi.mocked(api.getVapidPublicKey).mockResolvedValue('server-vapid-key')
      vi.mocked(api.subscribePush).mockResolvedValue(undefined)

      const usePushNotifications = await loadUsePushNotifications()
      const { registerSubscription } = usePushNotifications()
      const result = await registerSubscription()

      expect(result).toBe(true)
      expect(api.getVapidPublicKey).toHaveBeenCalled()
    })

    it('sets error when server VAPID key fetch fails', async () => {
      setupBrowserMocks()

      await vi.stubEnv('VITE_VAPID_PUBLIC_KEY', '')

      vi.mocked(api.getVapidPublicKey).mockRejectedValue(new Error('Server error'))

      const usePushNotifications = await loadUsePushNotifications()
      const { registerSubscription, isSubscribed, error } = usePushNotifications()
      const result = await registerSubscription()

      expect(result).toBe(false)
      expect(error.value).toBe('Could not retrieve push configuration from the server.')
      expect(isSubscribed.value).toBe(false)
    })

    it('sets error when not supported', async () => {
      vi.stubGlobal('navigator', {})
      const usePushNotifications = await loadUsePushNotifications()
      const { registerSubscription, error } = usePushNotifications()

      const result = await registerSubscription()

      expect(result).toBe(false)
      expect(error.value).toBe('Push notifications are not supported on this device.')
    })

    it('returns false when permission is denied', async () => {
      vi.stubGlobal('navigator', { serviceWorker: {} })
      vi.stubGlobal('Notification', {
        requestPermission: vi.fn().mockResolvedValue('denied'),
        permission: 'default',
      })
      const usePushNotifications = await loadUsePushNotifications()
      const { registerSubscription, error } = usePushNotifications()

      const result = await registerSubscription()

      expect(result).toBe(false)
      expect(error.value).toBe('Permission to send notifications was denied.')
    })

    it('fails with a timeout error when the service worker never becomes ready', async () => {
      vi.useFakeTimers()
      try {
        vi.stubGlobal('navigator', {
          serviceWorker: { ready: new Promise(() => {}) },
        })
        vi.stubGlobal('Notification', {
          requestPermission: vi.fn().mockResolvedValue('granted'),
          permission: 'default',
        })
        vi.stubGlobal('window', { ...window, PushManager: {} })
        await vi.stubEnv('VITE_VAPID_PUBLIC_KEY', 'dGVzdC12YXBpZC1rZXk')

        const mod = await import('@/composables/usePushNotifications')
        const { registerSubscription, error, isSubscribed } = mod.usePushNotifications()

        const resultPromise = registerSubscription()
        await vi.advanceTimersByTimeAsync(mod.SERVICE_WORKER_READY_TIMEOUT_MS)

        expect(await resultPromise).toBe(false)
        expect(error.value).toBe(
          "Could not connect to the app's service worker. Please reload and try again.",
        )
        expect(isSubscribed.value).toBe(false)
      } finally {
        vi.useRealTimers()
      }
    })
  })

  describe('mount probe', () => {
    function stubProbeEnvironment({
      permission = 'default',
      subscription = null,
    }: { permission?: NotificationPermission; subscription?: unknown } = {}) {
      const getSubscription = vi.fn().mockResolvedValue(subscription)
      const getRegistration = vi.fn().mockResolvedValue({
        pushManager: { getSubscription },
      })
      vi.stubGlobal('navigator', { serviceWorker: { getRegistration } })
      vi.stubGlobal('Notification', { permission, requestPermission: vi.fn() })
      vi.stubGlobal('window', { ...window, PushManager: {} })
      return { getRegistration, getSubscription }
    }

    it('reads an already granted permission immediately', async () => {
      stubProbeEnvironment({ permission: 'granted' })

      const usePushNotifications = await loadUsePushNotifications()
      const { permission } = usePushNotifications()

      expect(permission.value).toBe('granted')
    })

    it('reads an already denied permission immediately', async () => {
      stubProbeEnvironment({ permission: 'denied' })

      const usePushNotifications = await loadUsePushNotifications()
      const { permission } = usePushNotifications()

      expect(permission.value).toBe('denied')
    })

    it('detects an existing push subscription on creation', async () => {
      const { getSubscription } = stubProbeEnvironment({
        permission: 'granted',
        subscription: { endpoint: 'https://example.com/push' },
      })

      const usePushNotifications = await loadUsePushNotifications()
      const { isSubscribed } = usePushNotifications()

      await vi.waitFor(() => expect(isSubscribed.value).toBe(true))
      expect(getSubscription).toHaveBeenCalledTimes(1)
    })

    it('stays unsubscribed when no registration or subscription exists', async () => {
      stubProbeEnvironment()

      const usePushNotifications = await loadUsePushNotifications()
      const { isSubscribed, permission } = usePushNotifications()
      await flushPromises()

      expect(permission.value).toBe('default')
      expect(isSubscribed.value).toBe(false)
    })
  })

  describe('syncSubscriptionAfterLogin', () => {
    function stubSyncEnvironment(subscription: unknown) {
      const existing = subscription as PushSubscription | null
      const getSubscription = vi.fn().mockResolvedValue(existing)
      const getRegistration = vi.fn().mockResolvedValue({
        pushManager: { getSubscription },
      })
      vi.stubGlobal('navigator', { serviceWorker: { getRegistration } })
      vi.stubGlobal('Notification', {
        permission: 'granted',
        requestPermission: vi.fn(),
      })
      vi.stubGlobal('window', { ...window, PushManager: {} })
      return { getRegistration, getSubscription }
    }

    it('registers an existing browser subscription under the active account', async () => {
      const subscription = { endpoint: 'https://example.com/push' } as PushSubscription
      const { getSubscription } = stubSyncEnvironment(subscription)
      vi.mocked(api.subscribePush).mockResolvedValue(undefined)

      const usePushNotifications = await loadUsePushNotifications()
      const { syncSubscriptionAfterLogin, isSubscribed, error } = usePushNotifications()
      await flushPromises()
      isSubscribed.value = false
      getSubscription.mockClear()

      await syncSubscriptionAfterLogin()

      expect(getSubscription).toHaveBeenCalledTimes(1)
      expect(api.subscribePush).toHaveBeenCalledWith(subscription)
      expect(isSubscribed.value).toBe(true)
      expect(error.value).toBeNull()
    })

    it('does nothing when there is no browser subscription', async () => {
      stubSyncEnvironment(null)
      vi.mocked(api.subscribePush).mockResolvedValue(undefined)

      const usePushNotifications = await loadUsePushNotifications()
      const { syncSubscriptionAfterLogin, isSubscribed, error } = usePushNotifications()

      await syncSubscriptionAfterLogin()

      expect(api.subscribePush).not.toHaveBeenCalled()
      expect(isSubscribed.value).toBe(false)
      expect(error.value).toBeNull()
    })

    it('records an error without throwing when registering fails', async () => {
      const subscription = { endpoint: 'https://example.com/push' } as PushSubscription
      stubSyncEnvironment(subscription)
      vi.mocked(api.subscribePush).mockRejectedValue(new Error('Server unavailable'))

      const usePushNotifications = await loadUsePushNotifications()
      const { syncSubscriptionAfterLogin, isSubscribed, error } = usePushNotifications()
      await flushPromises()
      isSubscribed.value = false

      await expect(syncSubscriptionAfterLogin()).resolves.toBeUndefined()
      expect(error.value).toBe('Server unavailable')
      expect(isSubscribed.value).toBe(false)
    })

    it('does nothing when the user is not authenticated', async () => {
      authState.isAuthenticated = false
      const { getRegistration } = stubSyncEnvironment({
        endpoint: 'https://example.com/push',
      })

      const usePushNotifications = await loadUsePushNotifications()
      const { syncSubscriptionAfterLogin } = usePushNotifications()
      await flushPromises()
      getRegistration.mockClear()

      await syncSubscriptionAfterLogin()

      expect(getRegistration).not.toHaveBeenCalled()
      expect(api.subscribePush).not.toHaveBeenCalled()
    })
  })

  describe('detachSubscription', () => {
    function stubDetachEnvironment(subscription: unknown) {
      const existing = subscription as PushSubscription | null
      const getSubscription = vi.fn().mockResolvedValue(existing)
      const getRegistration = vi.fn().mockResolvedValue({
        pushManager: { getSubscription },
      })
      vi.stubGlobal('navigator', { serviceWorker: { getRegistration } })
      vi.stubGlobal('Notification', {
        permission: 'granted',
        requestPermission: vi.fn(),
      })
      vi.stubGlobal('window', { ...window, PushManager: {} })
      return { getRegistration, getSubscription }
    }

    it('unsubscribes the existing browser subscription endpoint on the server', async () => {
      const subscription = { endpoint: 'https://example.com/push' } as PushSubscription
      const { getSubscription } = stubDetachEnvironment(subscription)
      vi.mocked(api.unsubscribePush).mockResolvedValue(undefined)

      const usePushNotifications = await loadUsePushNotifications()
      const { detachSubscription } = usePushNotifications()
      await flushPromises()
      getSubscription.mockClear()

      await detachSubscription()

      expect(getSubscription).toHaveBeenCalledTimes(1)
      expect(api.unsubscribePush).toHaveBeenCalledWith('https://example.com/push')
    })

    it('does nothing when there is no browser subscription', async () => {
      stubDetachEnvironment(null)
      vi.mocked(api.unsubscribePush).mockResolvedValue(undefined)

      const usePushNotifications = await loadUsePushNotifications()
      const { detachSubscription } = usePushNotifications()

      await detachSubscription()

      expect(api.unsubscribePush).not.toHaveBeenCalled()
    })

    it('swallows errors from unsubscribePush', async () => {
      const subscription = { endpoint: 'https://example.com/push' } as PushSubscription
      stubDetachEnvironment(subscription)
      vi.mocked(api.unsubscribePush).mockRejectedValue(new Error('Server unavailable'))

      const usePushNotifications = await loadUsePushNotifications()
      const { detachSubscription, error } = usePushNotifications()
      await flushPromises()

      await expect(detachSubscription()).resolves.toBeUndefined()
      expect(api.unsubscribePush).toHaveBeenCalledWith('https://example.com/push')
      expect(error.value).toBeNull()
    })
  })
})
