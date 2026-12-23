import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { mount } from '@vue/test-utils'

import App from '@/App.vue'
import { withI18n } from './helpers/i18n'

const mocks = vi.hoisted(() => ({
  auth: {
    isAuthenticated: true,
    player: { id: 'p1' } as { id: string } | null,
    logout: vi.fn(),
  },
  game: {
    recentGames: [] as Array<{ id: string; status: number }>,
    loadMyGames: vi.fn(),
  },
  installPrompt: null as null | {
    isStandalone: { value: boolean }
    isMenuEntryVisible: { value: boolean }
    open: ReturnType<typeof vi.fn>
  },
  push: null as null | {
    isSupported: { value: boolean }
    isSubscribed: { value: boolean }
    permission: { value: NotificationPermission }
    error: { value: string | null }
    registerSubscription: ReturnType<typeof vi.fn>
    syncSubscriptionAfterLogin: ReturnType<typeof vi.fn>
    detachSubscription: ReturnType<typeof vi.fn>
  },
  routerPush: vi.fn(),
  toast: vi.fn(),
  checkPendingTags: vi.fn(),
  openInstallPrompt: vi.fn(),
  registerSubscription: vi.fn(),
  syncSubscriptionAfterLogin: vi.fn(),
  detachSubscription: vi.fn(),
}))

vi.mock('@/stores', () => ({
  useAuthStore: () => mocks.auth,
  useGameStore: () => mocks.game,
}))

vi.mock('@/composables/useInstallPrompt', async () => {
  const { ref } = await import('vue')
  const installPrompt = {
    isStandalone: ref(true),
    isMenuEntryVisible: ref(false),
    open: mocks.openInstallPrompt,
  }
  mocks.installPrompt = installPrompt
  return {
    useInstallPrompt: () => installPrompt,
  }
})

vi.mock('@/composables/usePushNotifications', async () => {
  const { ref } = await import('vue')
  const push = {
    isSupported: ref(true),
    isSubscribed: ref(false),
    permission: ref<NotificationPermission>('default'),
    error: ref<string | null>(null),
    registerSubscription: mocks.registerSubscription,
    syncSubscriptionAfterLogin: mocks.syncSubscriptionAfterLogin,
    detachSubscription: mocks.detachSubscription,
  }
  mocks.push = push
  return {
    usePushNotifications: () => push,
  }
})

vi.mock('@/composables/usePendingTagRedirect', () => ({
  usePendingTagRedirect: () => ({ checkPendingTags: mocks.checkPendingTags }),
}))

vi.mock('@/composables/useToast', () => ({
  useToast: () => ({ toast: mocks.toast }),
}))

vi.mock('@/components/ThemeToggle.vue', () => ({
  default: {
    name: 'ThemeToggle',
    setup: () => () => null,
  },
}))

vi.mock('vue-router', () => ({
  RouterLink: { name: 'RouterLink' },
  RouterView: { name: 'RouterView' },
  useRouter: () => ({ push: mocks.routerPush }),
}))

const mountedWrappers: Array<{ unmount: () => void }> = []

function installPrompt() {
  if (!mocks.installPrompt) throw new Error('Install prompt mock was not initialised')
  return mocks.installPrompt
}

function pushNotifications() {
  if (!mocks.push) throw new Error('Push notifications mock was not initialised')
  return mocks.push
}

function mountApp() {
  const options = withI18n()
  const wrapper = mount(App, {
    attachTo: document.body,
    global: {
      ...options.global,
      stubs: {
        DevPlayerSwitcher: true,
        InstallPrompt: true,
        LanguageSwitcher: true,
        NotificationPrompt: true,
        RouterLink: true,
        RouterView: true,
        ThemeToggle: true,
        Toast: true,
      },
    },
  })
  mountedWrappers.push(wrapper)
  return wrapper
}

function hasNotificationEntry(wrapper: ReturnType<typeof mount>) {
  return wrapper
    .findAll('button.mobile-nav__item')
    .some((button) => button.text().includes('Enable notifications'))
}

beforeEach(() => {
  vi.clearAllMocks()
  mocks.auth.isAuthenticated = true
  mocks.auth.player = { id: 'p1' }
  mocks.game.recentGames = []
  mocks.game.loadMyGames.mockReset().mockResolvedValue(undefined)
  installPrompt().isStandalone.value = true
  installPrompt().isMenuEntryVisible.value = false
  pushNotifications().isSupported.value = true
  pushNotifications().isSubscribed.value = false
  pushNotifications().permission.value = 'default'
  pushNotifications().error.value = null
  mocks.registerSubscription.mockReset().mockResolvedValue(true)
  mocks.syncSubscriptionAfterLogin.mockReset()
  mocks.detachSubscription.mockReset().mockResolvedValue(undefined)
  mocks.checkPendingTags.mockReset().mockResolvedValue(undefined)
  mocks.routerPush.mockReset()
  mocks.toast.mockReset()
  document.body.innerHTML = ''
})

afterEach(() => {
  for (const wrapper of mountedWrappers.splice(0)) wrapper.unmount()
  document.body.innerHTML = ''
})

describe('App.vue notification menu entry', () => {
  it('hides the notification entry when the app is not running in standalone mode', async () => {
    installPrompt().isStandalone.value = false
    const wrapper = mountApp()

    await wrapper.find('#mobile-nav-toggle').trigger('click')

    expect(hasNotificationEntry(wrapper)).toBe(false)
  })

  it('shows the notification entry while the installed app is running', async () => {
    installPrompt().isStandalone.value = true
    const wrapper = mountApp()

    await wrapper.find('#mobile-nav-toggle').trigger('click')

    expect(hasNotificationEntry(wrapper)).toBe(true)
  })
})

describe('App.vue install menu entry', () => {
  function hasInstallEntry(wrapper: ReturnType<typeof mount>) {
    return wrapper
      .findAll('button.mobile-nav__item')
      .some((button) => button.text().includes('Install app'))
  }

  it('hides the install entry while the app is already installed', async () => {
    installPrompt().isMenuEntryVisible.value = false
    const wrapper = mountApp()

    await wrapper.find('#mobile-nav-toggle').trigger('click')

    expect(hasInstallEntry(wrapper)).toBe(false)
  })

  it('shows the install entry while installing is available and opens the popup on click', async () => {
    installPrompt().isMenuEntryVisible.value = true
    const wrapper = mountApp()

    await wrapper.find('#mobile-nav-toggle').trigger('click')

    const entry = wrapper
      .findAll('button.mobile-nav__item')
      .find((button) => button.text().includes('Install app'))
    expect(entry).toBeDefined()
    await entry?.trigger('click')
    expect(mocks.openInstallPrompt).toHaveBeenCalledOnce()
  })
})
