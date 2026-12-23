import { describe, it, expect, beforeEach, vi } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import { nextTick } from 'vue'

import NotificationPrompt from '@/components/NotificationPrompt.vue'
import { clearToasts, useToast } from '@/composables/useToast'
import { useNotificationPrompt } from '@/composables/useNotificationPrompt'
import { withI18n } from '../helpers/i18n'

const { mockEnable, mockDismiss, mockCheck } = vi.hoisted(() => ({
  mockEnable: vi.fn(),
  mockDismiss: vi.fn(),
  mockCheck: vi.fn(),
}))

vi.mock('@/composables/useNotificationPrompt', async () => {
  const { ref } = await import('vue')
  const isVisible = ref(false)
  return {
    useNotificationPrompt: () => ({
      isVisible,
      check: mockCheck,
      enable: mockEnable,
      dismiss: mockDismiss,
      push: { error: ref<string | null>(null) },
    }),
  }
})

function setVisible(isVisible: boolean) {
  const prompt = useNotificationPrompt() as unknown as { isVisible: { value: boolean } }
  prompt.isVisible.value = isVisible
}

async function mountPrompt(isVisible = true) {
  const wrapper = mount(NotificationPrompt, { attachTo: document.body, ...withI18n() })
  setVisible(isVisible)
  await nextTick()
  return wrapper
}

function actionButtons() {
  return Array.from(
    document.body.querySelectorAll<HTMLButtonElement>('.notification-prompt__actions button'),
  )
}

beforeEach(() => {
  vi.clearAllMocks()
  clearToasts()
  document.body.innerHTML = ''
})

describe('NotificationPrompt.vue', () => {
  it('renders nothing while the prompt is not due', async () => {
    await mountPrompt(false)

    expect(document.body.querySelector('.notification-prompt')).toBeNull()
  })

  it('checks the browser state when the app opens', () => {
    mount(NotificationPrompt, { attachTo: document.body, ...withI18n() })

    expect(mockCheck).toHaveBeenCalledTimes(1)
  })

  it('explains what notifications are for', async () => {
    await mountPrompt()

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
    mockEnable.mockResolvedValue('enabled')
    await mountPrompt()

    actionButtons()[0].click()
    await flushPromises()

    expect(mockEnable).toHaveBeenCalledTimes(1)
    expect(useToast().toasts.value).toEqual([
      expect.objectContaining({ message: 'Notifications are on', type: 'success' }),
    ])
  })

  it('explains how to undo a denied permission', async () => {
    mockEnable.mockResolvedValue('denied')
    await mountPrompt()

    actionButtons()[0].click()
    await flushPromises()

    expect(useToast().toasts.value).toEqual([
      expect.objectContaining({
        message: 'You blocked notifications. Turn them on in your browser settings.',
        type: 'warning',
      }),
    ])
  })

  it('reports a failure to subscribe', async () => {
    mockEnable.mockResolvedValue('failed')
    await mountPrompt()

    actionButtons()[0].click()
    await flushPromises()

    expect(useToast().toasts.value).toEqual([
      expect.objectContaining({
        message: "Couldn't enable notifications. Try again later.",
        type: 'error',
      }),
    ])
  })

  it('dismisses the prompt without asking for permission', async () => {
    await mountPrompt()

    actionButtons()[1].click()
    await flushPromises()

    expect(mockDismiss).toHaveBeenCalledTimes(1)
    expect(mockEnable).not.toHaveBeenCalled()
  })
})
