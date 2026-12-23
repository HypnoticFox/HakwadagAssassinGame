import { afterEach, beforeEach, describe, it, expect, vi } from 'vitest'
import { mount } from '@vue/test-utils'
import { nextTick } from 'vue'

import NotificationPrompt from '@/components/NotificationPrompt.vue'
import { clearToasts, useToast } from '@/composables/useToast'
import { withI18n } from '../helpers/i18n'

const { authState, installState, mockHasSubscription, mockPermission, mockRegisterSubscription } =
  vi.hoisted(() => ({
    authState: { isAuthenticated: true },
    installState: {
      installPrompt: null as null | {
        isStandalone: { value: boolean }
        isPending: { value: boolean }
      },
    },
    mockHasSubscription: vi.fn(),
    mockPermission: { value: 'default' as NotificationPermission },
    mockRegisterSubscription: vi.fn(),
  }))

vi.mock('@/stores', () => ({
  useAuthStore: () => authState,
}))

vi.mock('@/composables/useInstallPrompt', async () => {
  const { ref } = await import('vue')
  const installPrompt = {
    isStandalone: ref(false),
    isPending: ref(false),
  }
  installState.installPrompt = installPrompt
  return {
    useInstallPrompt: () => installPrompt,
  }
})

vi.mock('@/composables/pushProbe', () => ({
  hasPushSubscription: mockHasSubscription,
  readNotificationPermission: () => mockPermission.value,
}))

vi.mock('@/composables/usePushNotifications', async () => {
  const { ref } = await import('vue')
  return {
    usePushNotifications: () => ({
      error: ref<string | null>(null),
      registerSubscription: mockRegisterSubscription,
    }),
  }
})

const DISMISS_KEY = 'hakwadag_notification_prompt_dismissed_at'
const SHOW_DELAY_MS = 1500
const mountedWrappers: Array<{ unmount: () => void }> = []

function installPrompt() {
  if (!installState.installPrompt) throw new Error('Install prompt mock was not initialised')
  return installState.installPrompt
}

function mountPrompt() {
  const wrapper = mount(NotificationPrompt, { attachTo: document.body, ...withI18n() })
  mountedWrappers.push(wrapper)
  return wrapper
}

async function settleBrowserCheck() {
  await Promise.resolve()
  await nextTick()
}

async function mountVisiblePrompt() {
  installPrompt().isStandalone.value = true
  const wrapper = mountPrompt()
  await settleBrowserCheck()
  await vi.advanceTimersByTimeAsync(SHOW_DELAY_MS)
  await nextTick()
  return wrapper
}

async function settleClick() {
  await Promise.resolve()
  await Promise.resolve()
  await nextTick()
}

function actionButtons() {
  return Array.from(
    document.body.querySelectorAll<HTMLButtonElement>('.notification-prompt__actions button'),
  )
}

beforeEach(() => {
  vi.clearAllMocks()
  vi.useFakeTimers()
  clearToasts()
  localStorage.clear()
  document.body.innerHTML = ''
  authState.isAuthenticated = true
  installPrompt().isStandalone.value = false
  installPrompt().isPending.value = false
  mockPermission.value = 'default'
  mockHasSubscription.mockReset().mockResolvedValue(false)
  mockRegisterSubscription.mockReset().mockResolvedValue(true)

  vi.stubGlobal('Notification', { permission: 'default' })
  vi.stubGlobal('navigator', { serviceWorker: {} })
  vi.stubGlobal('PushManager', function PushManager() {})
})

afterEach(() => {
  for (const wrapper of mountedWrappers.splice(0)) wrapper.unmount()
  document.body.innerHTML = ''
  vi.useRealTimers()
  vi.unstubAllGlobals()
})

describe('NotificationPrompt.vue', () => {
  it('renders nothing before the prompt delay elapses', async () => {
    installPrompt().isStandalone.value = true
    mountPrompt()
    await settleBrowserCheck()

    expect(document.body.querySelector('.notification-prompt')).toBeNull()
  })

  it('renders nothing when the app is not running in standalone mode', async () => {
    mountPrompt()
    await settleBrowserCheck()
    await vi.advanceTimersByTimeAsync(SHOW_DELAY_MS)

    expect(document.body.querySelector('.notification-prompt')).toBeNull()
  })

  it('checks the browser state when the app opens', () => {
    mountPrompt()

    expect(mockHasSubscription).toHaveBeenCalledTimes(1)
  })

  it('explains what notifications are for', async () => {
    await mountVisiblePrompt()

    const prompt = document.body.querySelector('.notification-prompt')
    expect(prompt).not.toBeNull()
    expect(prompt?.textContent).toContain('Stay in the loop')
    expect(prompt?.textContent).toContain('Tags and new assignments arrive as push notifications')
    expect(actionButtons().map((button) => button.textContent?.trim())).toEqual([
      'Enable notifications',
      'Not now',
    ])
  })

  it('subscribes on enable and confirms with a toast', async () => {
    await mountVisiblePrompt()

    actionButtons()[0].click()
    await settleClick()

    expect(mockRegisterSubscription).toHaveBeenCalledTimes(1)
    expect(useToast().toasts.value).toEqual([
      expect.objectContaining({ message: 'Notifications are on', type: 'success' }),
    ])
  })

  it('explains how to undo a denied permission', async () => {
    await mountVisiblePrompt()
    mockPermission.value = 'denied'
    mockRegisterSubscription.mockResolvedValue(false)

    actionButtons()[0].click()
    await settleClick()

    expect(useToast().toasts.value).toEqual([
      expect.objectContaining({
        message: 'You blocked notifications. Turn them on in your browser settings.',
        type: 'warning',
      }),
    ])
  })

  it('reports a failure to subscribe', async () => {
    await mountVisiblePrompt()
    mockRegisterSubscription.mockResolvedValue(false)

    actionButtons()[0].click()
    await settleClick()

    expect(useToast().toasts.value).toEqual([
      expect.objectContaining({
        message: "Couldn't enable notifications. Try again later.",
        type: 'error',
      }),
    ])
  })

  it('dismisses the prompt without asking for permission', async () => {
    await mountVisiblePrompt()

    actionButtons()[1].click()
    await nextTick()

    expect(localStorage.getItem(DISMISS_KEY)).not.toBeNull()
    expect(mockRegisterSubscription).not.toHaveBeenCalled()
  })
})
