import { describe, it, expect, beforeEach, afterEach, vi } from 'vitest'
import { nextTick } from 'vue'

import { useInstallPrompt } from '@/composables/useInstallPrompt'
import { useNotificationPrompt } from '@/composables/useNotificationPrompt'

const { authState, pushMock } = vi.hoisted(() => ({
  authState: { isAuthenticated: true },
  pushMock: { registerSubscription: vi.fn() },
}))

vi.mock('@/stores', () => ({
  useAuthStore: () => authState,
}))

vi.mock('@/composables/usePushNotifications', () => ({
  usePushNotifications: () => pushMock,
}))

vi.mock('@/composables/useInstallPrompt', async () => {
  const { ref } = await import('vue')
  const isPending = ref(false)
  const isStandalone = ref(false)
  return {
    useInstallPrompt: () => ({ isPending, isStandalone }),
  }
})

const DISMISS_KEY = 'hakwadag_notification_prompt_dismissed_at'
const SHOW_DELAY_MS = 1500
const DAY_MS = 24 * 60 * 60 * 1000

interface BrowserOptions {
  permission?: NotificationPermission
  subscription?: unknown
  pushManager?: boolean
}

function stubBrowser({
  permission = 'default',
  subscription = null,
  pushManager = true,
}: BrowserOptions = {}) {
  vi.stubGlobal('Notification', { permission })

  vi.stubGlobal('navigator', {
    serviceWorker: {
      getRegistration: vi.fn().mockResolvedValue({
        pushManager: {
          getSubscription: vi.fn().mockResolvedValue(subscription),
        },
      }),
    },
  })

  if (pushManager) {
    vi.stubGlobal('PushManager', function PushManager() {})
    return
  }

  const win = { ...window } as Record<string, unknown>
  delete win.PushManager
  vi.stubGlobal('window', win)
}

/** The mocked install prompt, so a test can park or release that other ask. */
function installPending() {
  return useInstallPrompt().isPending as unknown as { value: boolean }
}

function installStandalone() {
  return useInstallPrompt().isStandalone as unknown as { value: boolean }
}

async function setup(options: BrowserOptions = {}) {
  stubBrowser(options)
  const prompt = useNotificationPrompt()
  await prompt.check()
  await nextTick()
  await vi.advanceTimersByTimeAsync(SHOW_DELAY_MS)
  return prompt
}

beforeEach(() => {
  vi.clearAllMocks()
  vi.useFakeTimers()
  localStorage.clear()
  authState.isAuthenticated = true
  installPending().value = false
  installStandalone().value = true
  pushMock.registerSubscription.mockResolvedValue(true)
})

afterEach(() => {
  vi.useRealTimers()
  vi.unstubAllGlobals()
})

describe('useNotificationPrompt', () => {
  it('appears in standalone mode when the browser never asked for permission', async () => {
    const { isVisible } = await setup()

    expect(isVisible.value).toBe(true)
  })

  it('does not appear when the app is not running in standalone mode', async () => {
    installStandalone().value = false
    const { isVisible } = await setup()

    expect(isVisible.value).toBe(false)
  })

  it('waits a moment before appearing', async () => {
    stubBrowser()
    const prompt = useNotificationPrompt()

    await prompt.check()
    await nextTick()

    expect(prompt.isVisible.value).toBe(false)

    await vi.advanceTimersByTimeAsync(SHOW_DELAY_MS)

    expect(prompt.isVisible.value).toBe(true)
  })

  it('does not appear before the browser state was checked', async () => {
    stubBrowser()
    const { isVisible } = useNotificationPrompt()

    await vi.advanceTimersByTimeAsync(SHOW_DELAY_MS)

    expect(isVisible.value).toBe(false)
  })

  it('does not appear when the user is logged out', async () => {
    authState.isAuthenticated = false
    const { isVisible } = await setup()

    expect(isVisible.value).toBe(false)
  })

  it('does not appear when permission was already granted', async () => {
    const { isVisible } = await setup({ permission: 'granted' })

    expect(isVisible.value).toBe(false)
  })

  it('does not appear when permission was denied', async () => {
    const { isVisible } = await setup({ permission: 'denied' })

    expect(isVisible.value).toBe(false)
  })

  it('does not appear when a push subscription already exists', async () => {
    const { isVisible } = await setup({ subscription: { endpoint: 'https://example.com/push' } })

    expect(isVisible.value).toBe(false)
  })

  it('does not appear when the browser cannot push', async () => {
    const { isVisible } = await setup({ pushManager: false })

    expect(isVisible.value).toBe(false)
  })

  it('waits for the install popup to be settled', async () => {
    installPending().value = true
    const { isVisible } = await setup()

    expect(isVisible.value).toBe(false)

    installPending().value = false
    await nextTick()
    await vi.advanceTimersByTimeAsync(SHOW_DELAY_MS)

    expect(isVisible.value).toBe(true)
  })

  it('does not appear right after a dismissal', async () => {
    localStorage.setItem(DISMISS_KEY, String(Date.now() - DAY_MS))
    const { isVisible } = await setup()

    expect(isVisible.value).toBe(false)
  })

  it('appears again once the dismissal is older than three days', async () => {
    localStorage.setItem(DISMISS_KEY, String(Date.now() - 4 * DAY_MS))
    const { isVisible } = await setup()

    expect(isVisible.value).toBe(true)
  })

  it('stays away after the user dismissed it', async () => {
    const { isVisible, dismiss } = await setup()

    dismiss()

    expect(isVisible.value).toBe(false)
    expect(localStorage.getItem(DISMISS_KEY)).not.toBeNull()
  })

  it('subscribes on enable and never asks again', async () => {
    const { isVisible, enable } = await setup()
    vi.stubGlobal('Notification', { permission: 'granted' })

    const outcome = await enable()

    expect(pushMock.registerSubscription).toHaveBeenCalledTimes(1)
    expect(outcome).toBe('enabled')
    expect(isVisible.value).toBe(false)
  })

  it('reports a denied permission and never asks again', async () => {
    const { isVisible, enable } = await setup()
    pushMock.registerSubscription.mockResolvedValue(false)
    vi.stubGlobal('Notification', { permission: 'denied' })

    const outcome = await enable()

    expect(outcome).toBe('denied')
    expect(isVisible.value).toBe(false)
  })

  it('keeps the prompt around when subscribing failed for another reason', async () => {
    const { isVisible, enable } = await setup()
    pushMock.registerSubscription.mockResolvedValue(false)

    const outcome = await enable()

    expect(outcome).toBe('failed')
    expect(isVisible.value).toBe(true)
  })
})
