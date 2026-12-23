import { describe, it, expect, beforeEach, vi } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'

import { clearToasts, useToast } from '@/composables/useToast'
import HomeView from '@/views/HomeView.vue'
import { withI18n } from '../helpers/i18n'

const { mockApi, mockAuthStore, mockGameStore, mockRouterPush, mockPushState, mockInstallState } =
  vi.hoisted(() => {
    return {
      mockApi: {
        updatePlayer: vi.fn(),
      },
      mockAuthStore: {
        player: null as { id: string; email: string; displayName: string } | null,
        setPlayer: vi.fn(),
      },
      mockGameStore: {
        recentGames: [],
        isLoading: false,
        loadMyGames: vi.fn(),
        joinGame: vi.fn(),
      },
      mockRouterPush: vi.fn(),
      mockPushState: {
        push: null as null | {
          isSupported: { value: boolean }
          permission: { value: NotificationPermission }
          isSubscribed: { value: boolean }
          error: { value: string | null }
          registerSubscription: ReturnType<typeof vi.fn>
        },
      },
      mockInstallState: {
        installPrompt: null as null | {
          isStandalone: { value: boolean }
        },
      },
    }
  })

vi.mock('@/api/client', () => ({
  api: mockApi,
}))

vi.mock('@/stores', () => ({
  useAuthStore: () => mockAuthStore,
  useGameStore: () => mockGameStore,
}))

vi.mock('vue-router', () => ({
  useRouter: () => ({
    push: mockRouterPush,
  }),
}))

vi.mock('@/composables/usePushNotifications', async () => {
  const { ref } = await import('vue')
  const push = {
    isSupported: ref(true),
    permission: ref<NotificationPermission>('default'),
    isSubscribed: ref(false),
    error: ref<string | null>(null),
    registerSubscription: vi.fn(),
  }
  mockPushState.push = push
  return {
    usePushNotifications: () => push,
  }
})

vi.mock('@/composables/useInstallPrompt', async () => {
  const { ref } = await import('vue')
  const installPrompt = {
    isStandalone: ref(true),
  }
  mockInstallState.installPrompt = installPrompt
  return {
    useInstallPrompt: () => installPrompt,
  }
})

function mockPush() {
  if (!mockPushState.push) throw new Error('Push mock was not initialised')
  return mockPushState.push
}

function mockInstallPrompt() {
  if (!mockInstallState.installPrompt) throw new Error('Install prompt mock was not initialised')
  return mockInstallState.installPrompt
}

function mockPlayer() {
  return { id: 'p1', email: 'alice@example.com', displayName: 'Alice' }
}

beforeEach(() => {
  vi.clearAllMocks()
  clearToasts()
  mockAuthStore.player = mockPlayer()
  mockGameStore.recentGames = []
  mockGameStore.isLoading = false
  mockInstallPrompt().isStandalone.value = true
  const push = mockPushState.push
  if (push) {
    push.isSupported.value = true
    push.permission.value = 'default'
    push.isSubscribed.value = false
    push.error.value = null
    push.registerSubscription.mockReset().mockResolvedValue(true)
  }
})

describe('HomeView.vue', () => {
  it('renders the player display name', () => {
    const wrapper = mount(HomeView, withI18n())
    expect(wrapper.text()).toContain('Alice')
  })

  it('shows an inline input when the edit button is clicked', async () => {
    const wrapper = mount(HomeView, withI18n())

    await wrapper.find('.player-chip-action').trigger('click')

    const input = wrapper.find('.player-chip-input')
    expect(input.exists()).toBe(true)
    expect((input.element as HTMLInputElement).value).toBe('Alice')
    expect(wrapper.find('.player-chip-action--save').exists()).toBe(true)
    expect(wrapper.find('.player-chip-action--cancel').exists()).toBe(true)
  })

  it('calls updatePlayer and updates the store on save', async () => {
    const updated = { id: 'p1', email: 'alice@example.com', displayName: 'Ally' }
    mockApi.updatePlayer.mockResolvedValue(updated)

    const wrapper = mount(HomeView, withI18n())
    await wrapper.find('.player-chip-action').trigger('click')

    const input = wrapper.find('.player-chip-input')
    await input.setValue('Ally')
    await wrapper.find('.player-chip-action--save').trigger('click')
    await flushPromises()

    expect(mockApi.updatePlayer).toHaveBeenCalledWith('Ally')
    expect(mockAuthStore.setPlayer).toHaveBeenCalledWith(updated)
    expect(wrapper.find('.player-chip-input').exists()).toBe(false)
  })

  it('shows an error when updatePlayer fails', async () => {
    mockApi.updatePlayer.mockRejectedValue(new Error('Name taken'))

    const wrapper = mount(HomeView, withI18n())
    await wrapper.find('.player-chip-action').trigger('click')

    const input = wrapper.find('.player-chip-input')
    await input.setValue('Taken')
    await wrapper.find('.player-chip-action--save').trigger('click')
    await flushPromises()

    expect(wrapper.text()).toContain('Name taken')
    expect(mockAuthStore.setPlayer).not.toHaveBeenCalled()
  })

  it('shows the enable notifications button when permission was not asked yet', () => {
    const wrapper = mount(HomeView, withI18n())

    expect(wrapper.text()).toContain('Enable notifications')
  })

  it('hides the enable notifications button outside standalone mode', () => {
    mockInstallPrompt().isStandalone.value = false

    const wrapper = mount(HomeView, withI18n())

    expect(wrapper.text()).not.toContain('Enable notifications')
  })

  it('shows the enable notifications button when permission was denied', () => {
    mockPush().permission.value = 'denied'

    const wrapper = mount(HomeView, withI18n())

    expect(wrapper.text()).toContain('Enable notifications')
  })

  it('shows the enable notifications button when permission is granted without a subscription', () => {
    mockPush().permission.value = 'granted'

    const wrapper = mount(HomeView, withI18n())

    expect(wrapper.text()).toContain('Enable notifications')
  })

  it('hides the enable notifications button when already subscribed', () => {
    const push = mockPush()
    push.permission.value = 'granted'
    push.isSubscribed.value = true

    const wrapper = mount(HomeView, withI18n())

    expect(wrapper.text()).not.toContain('Enable notifications')
  })

  it('hides the enable notifications button when push is unsupported', () => {
    mockPush().isSupported.value = false

    const wrapper = mount(HomeView, withI18n())

    expect(wrapper.text()).not.toContain('Enable notifications')
  })

  it('shows an error toast when enabling notifications fails with an error', async () => {
    const push = mockPush()
    push.registerSubscription.mockImplementation(async () => {
      push.error.value = 'Could not connect to the app service worker.'
      return false
    })
    const wrapper = mount(HomeView, withI18n())
    const button = wrapper
      .findAll('button')
      .find((candidate) => candidate.text().includes('Enable notifications'))

    await button?.trigger('click')
    await flushPromises()

    const { toasts } = useToast()
    expect(toasts.value).toHaveLength(1)
    expect(toasts.value[0].message).toBe('Could not connect to the app service worker.')
    expect(toasts.value[0].type).toBe('error')
  })

  it('shows a success toast when enabling notifications succeeds', async () => {
    const push = mockPush()
    push.registerSubscription.mockImplementation(async () => {
      push.permission.value = 'granted'
      push.isSubscribed.value = true
      return true
    })
    const wrapper = mount(HomeView, withI18n())
    const button = wrapper
      .findAll('button')
      .find((candidate) => candidate.text().includes('Enable notifications'))

    await button?.trigger('click')
    await flushPromises()

    const { toasts } = useToast()
    expect(toasts.value.map((toast) => [toast.message, toast.type])).toEqual([
      ['Notifications are on', 'success'],
    ])
  })

  it('hides the enable notifications button once enabling succeeds', async () => {
    const push = mockPush()
    push.registerSubscription.mockImplementation(async () => {
      push.permission.value = 'granted'
      push.isSubscribed.value = true
      return true
    })
    const wrapper = mount(HomeView, withI18n())
    const button = wrapper
      .findAll('button')
      .find((candidate) => candidate.text().includes('Enable notifications'))

    expect(button).toBeDefined()
    await button?.trigger('click')
    await flushPromises()

    expect(push.registerSubscription).toHaveBeenCalledTimes(1)
    expect(wrapper.text()).not.toContain('Enable notifications')
  })

  it('returns to display mode without saving when cancel is clicked', async () => {
    const wrapper = mount(HomeView, withI18n())
    await wrapper.find('.player-chip-action').trigger('click')

    const input = wrapper.find('.player-chip-input')
    await input.setValue('Ignored')
    await wrapper.find('.player-chip-action--cancel').trigger('click')

    expect(mockApi.updatePlayer).not.toHaveBeenCalled()
    expect(wrapper.find('.player-chip-input').exists()).toBe(false)
    expect(wrapper.text()).toContain('Alice')
  })
})
