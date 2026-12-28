import { describe, it, expect, beforeEach, vi } from 'vitest'
import { mount, flushPromises } from '@vue/test-utils'

import DevPlayerSwitcher from '@/components/DevPlayerSwitcher.vue'
import Modal from '@/components/Modal.vue'
import { withI18n } from '../helpers/i18n'

const { mockApi, mockAuthStore, mockRouterPush } = vi.hoisted(() => {
  return {
    mockApi: {
      devLogin: vi.fn(),
      seedGame: vi.fn(),
      setToken: vi.fn(),
      devGetGamePlayers: vi.fn(),
      devGetGameAssignments: vi.fn(),
      devGetGameTags: vi.fn(),
      devSubmitTag: vi.fn(),
      devConfirmTag: vi.fn(),
      devDenyTag: vi.fn(),
      devEndGame: vi.fn(),
      devSeedFeed: vi.fn(),
      devSetPlayerScore: vi.fn(),
      devBackdatedTag: vi.fn(),
      devSetScheduledEnd: vi.fn(),
      devForceAssignment: vi.fn(),
      unsubscribePush: vi.fn(),
    },
    mockAuthStore: {
      player: null,
      devLogin: vi.fn(),
      logout: vi.fn(),
    },
    mockRouterPush: vi.fn(),
  }
})

vi.mock('@/api/client', () => ({
  api: mockApi,
}))

vi.mock('@/stores', () => ({
  useAuthStore: () => mockAuthStore,
}))

vi.mock('vue-router', () => ({
  useRouter: () => ({
    push: mockRouterPush,
  }),
}))

beforeEach(() => {
  vi.clearAllMocks()
  mockAuthStore.player = null
  vi.stubEnv('DEV', true)
  localStorage.clear()
  document.body.innerHTML = ''
})

function mockPlayer() {
  return {
    id: 'p1',
    email: 'dev@example.com',
    displayName: 'Dev Player',
  }
}

describe('DevPlayerSwitcher.vue', () => {
  it('does not render in production mode', () => {
    vi.stubEnv('DEV', false)
    const wrapper = mount(DevPlayerSwitcher, { ...withI18n() })
    expect(wrapper.find('.dev-switcher').exists()).toBe(false)
  })

  it('renders the toggle button in dev mode', () => {
    const wrapper = mount(DevPlayerSwitcher, { ...withI18n() })
    expect(wrapper.find('.dev-switcher__toggle').exists()).toBe(true)
    expect(wrapper.find('.dev-switcher__icon').exists()).toBe(true)
  })

  it('expands when the toggle is clicked', async () => {
    const wrapper = mount(DevPlayerSwitcher, { ...withI18n() })
    await wrapper.find('.dev-switcher__toggle').trigger('click')
    expect(wrapper.find('.dev-switcher__panel').exists()).toBe(true)
  })

  it('shows current player info when authenticated', async () => {
    mockAuthStore.player = mockPlayer()
    const wrapper = mount(DevPlayerSwitcher, { ...withI18n() })
    await wrapper.find('.dev-switcher__toggle').trigger('click')
    await flushPromises()

    expect(wrapper.text()).toContain('Dev Player')
    expect(wrapper.text()).toContain('dev@example.com')
  })

  it('shows not logged in when no player', async () => {
    const wrapper = mount(DevPlayerSwitcher, { ...withI18n() })
    await wrapper.find('.dev-switcher__toggle').trigger('click')
    await flushPromises()

    expect(wrapper.text()).toContain('Not logged in')
  })

  it('calls devLogin with the email when the dev login button is clicked', async () => {
    const wrapper = mount(DevPlayerSwitcher, { ...withI18n() })
    await wrapper.find('.dev-switcher__toggle').trigger('click')

    const input = wrapper.find('#dev-email')
    await input.setValue('tester@example.com')
    await wrapper.find('#dev-login-button').trigger('click')

    expect(mockAuthStore.devLogin).toHaveBeenCalledWith('tester@example.com')
  })

  it('calls seedGame and shows the seeded players list', async () => {
    const seeded = [
      { player: { id: 'p1', email: 'a@b.c', displayName: 'Alice' }, token: 't1' },
      { player: { id: 'p2', email: 'b@b.c', displayName: 'Bob' }, token: 't2' },
    ]
    mockApi.seedGame.mockResolvedValue({ game: { id: 'g1' }, players: seeded })

    const wrapper = mount(DevPlayerSwitcher, { ...withI18n() })
    await wrapper.find('.dev-switcher__toggle').trigger('click')

    await wrapper.find('#dev-player-count').setValue('3')
    await wrapper.find('#dev-seed-game-button').trigger('click')
    await flushPromises()

    expect(mockApi.seedGame).toHaveBeenCalledWith(3, true)
    expect(wrapper.text()).toContain('Alice')
    expect(wrapper.text()).toContain('Bob')
  })

  it('sets token and reloads when switching to a seeded player', async () => {
    const player = mockPlayer()
    mockApi.seedGame.mockResolvedValue({
      game: { id: 'g1' },
      players: [{ player, token: 'seed-token' }],
    })
    const reload = vi.fn()
    Object.defineProperty(window, 'location', {
      value: { reload },
      writable: true,
    })

    const wrapper = mount(DevPlayerSwitcher, { ...withI18n() })
    await wrapper.find('.dev-switcher__toggle').trigger('click')
    await wrapper.find('#dev-seed-game-button').trigger('click')
    await flushPromises()

    await wrapper.find('.dev-switcher__switch-button').trigger('click')

    expect(mockApi.setToken).toHaveBeenCalledWith('seed-token')
    expect(mockAuthStore.player).toEqual(player)
    expect(reload).toHaveBeenCalled()
  })

  it('detaches push subscription before clearing the token on logout', async () => {
    mockAuthStore.player = mockPlayer()
    const subscription = { endpoint: 'https://example.com/push' }
    const getSubscription = vi.fn().mockResolvedValue(subscription)
    const getRegistration = vi.fn().mockResolvedValue({
      pushManager: { getSubscription },
    })
    vi.stubGlobal('navigator', { serviceWorker: { getRegistration } })
    const reload = vi.fn()
    Object.defineProperty(window, 'location', {
      value: { reload },
      writable: true,
    })
    mockApi.unsubscribePush.mockResolvedValue(undefined)

    const wrapper = mount(DevPlayerSwitcher, { ...withI18n() })
    await wrapper.find('.dev-switcher__toggle').trigger('click')
    await wrapper.find('.dev-switcher__button--logout').trigger('click')
    await flushPromises()

    expect(mockApi.unsubscribePush).toHaveBeenCalledWith(subscription.endpoint)
    expect(mockAuthStore.logout).toHaveBeenCalledTimes(1)
    expect(mockApi.unsubscribePush.mock.invocationCallOrder[0]).toBeLessThan(
      mockAuthStore.logout.mock.invocationCallOrder[0],
    )
    expect(reload).toHaveBeenCalled()
    vi.unstubAllGlobals()
  })

  it('shows an error when devLogin fails', async () => {
    mockAuthStore.devLogin.mockRejectedValue(new Error('Dev login failed'))
    const wrapper = mount(DevPlayerSwitcher, { ...withI18n() })
    await wrapper.find('.dev-switcher__toggle').trigger('click')
    await wrapper.find('#dev-login-button').trigger('click')
    await flushPromises()

    expect(wrapper.text()).toContain('Dev login failed')
  })

  it('navigates to the dev dashboard when the dashboard link is clicked', async () => {
    const wrapper = mount(DevPlayerSwitcher, { ...withI18n() })
    await wrapper.find('.dev-switcher__toggle').trigger('click')
    await wrapper.find('#dev-open-dashboard').trigger('click')

    expect(mockRouterPush).toHaveBeenCalledWith('/dev/dashboard')
  })

  it('disables quick action buttons when no game ID is set', async () => {
    const wrapper = mount(DevPlayerSwitcher, { ...withI18n() })
    await wrapper.find('.dev-switcher__toggle').trigger('click')

    const buttons = wrapper.findAll('.dev-switcher__quick-button')
    expect(buttons.length).toBe(4)
    for (const button of buttons) {
      expect(button.attributes('disabled')).toBeDefined()
    }
  })

  it('calls devSeedFeed and shows the seeded count when the seed feed button is clicked', async () => {
    mockApi.devSeedFeed.mockResolvedValue({ seededCount: 50 })

    const wrapper = mount(DevPlayerSwitcher, { ...withI18n() })
    await wrapper.find('.dev-switcher__toggle').trigger('click')
    await wrapper.find('#dev-quick-game-id').setValue('g1')
    await wrapper.find('#dev-seed-feed-button').trigger('click')
    await flushPromises()

    expect(mockApi.devSeedFeed).toHaveBeenCalledWith('g1', 50)
    expect(wrapper.text()).toContain('Seeded 50 feed entries')
  })

  it('disables the seed feed button when no game ID is set', async () => {
    const wrapper = mount(DevPlayerSwitcher, { ...withI18n() })
    await wrapper.find('.dev-switcher__toggle').trigger('click')

    expect(wrapper.find('#dev-seed-feed-button').attributes('disabled')).toBeDefined()
  })

  it('opens a confirmation modal instead of ending the game immediately', async () => {
    mockApi.devEndGame.mockResolvedValue({ id: 'g1', status: 2 })

    const wrapper = mount(DevPlayerSwitcher, { ...withI18n() })
    await wrapper.find('.dev-switcher__toggle').trigger('click')
    await wrapper.find('#dev-quick-game-id').setValue('g1')

    const endGameButton = wrapper.findAll('.dev-switcher__quick-button')[3]
    await endGameButton.trigger('click')
    await flushPromises()

    const modal = wrapper.findComponent(Modal)
    expect(modal.exists()).toBe(true)
    expect(modal.props('open')).toBe(true)
    expect(modal.props('title')).toBe('End game')
    expect(mockApi.devEndGame).not.toHaveBeenCalled()

    wrapper.unmount()
  })

  it('calls devEndGame when the confirm button is clicked', async () => {
    mockApi.devEndGame.mockResolvedValue({ id: 'g1', status: 2 })

    const wrapper = mount(DevPlayerSwitcher, { ...withI18n() })
    await wrapper.find('.dev-switcher__toggle').trigger('click')
    await wrapper.find('#dev-quick-game-id').setValue('g1')

    const endGameButton = wrapper.findAll('.dev-switcher__quick-button')[3]
    await endGameButton.trigger('click')
    await flushPromises()

    const footerButtons = document.body.querySelectorAll('.modal-footer button')
    expect(footerButtons).toHaveLength(2)
    ;(footerButtons[1] as HTMLElement).click()
    await flushPromises()

    expect(mockApi.devEndGame).toHaveBeenCalledWith('g1')
    expect(wrapper.text()).toContain('Game ended')

    wrapper.unmount()
  })

  it('does not call devEndGame when the cancel button is clicked', async () => {
    const wrapper = mount(DevPlayerSwitcher, { ...withI18n() })
    await wrapper.find('.dev-switcher__toggle').trigger('click')
    await wrapper.find('#dev-quick-game-id').setValue('g1')

    const endGameButton = wrapper.findAll('.dev-switcher__quick-button')[3]
    await endGameButton.trigger('click')
    await flushPromises()

    const footerButtons = document.body.querySelectorAll('.modal-footer button')
    expect(footerButtons).toHaveLength(2)
    ;(footerButtons[0] as HTMLElement).click()
    await flushPromises()

    expect(mockApi.devEndGame).not.toHaveBeenCalled()

    wrapper.unmount()
  })

  it('disables the test mechanics buttons when no game ID is set', async () => {
    const wrapper = mount(DevPlayerSwitcher, { ...withI18n() })
    await wrapper.find('.dev-switcher__toggle').trigger('click')

    for (const selector of [
      '#dev-set-score-button',
      '#dev-backdated-tag-button',
      '#dev-set-game-end-button',
      '#dev-force-assignment-button',
    ]) {
      expect(wrapper.find(selector).attributes('disabled')).toBeDefined()
    }
  })

  it('sets a player score and shows the updated score', async () => {
    mockApi.devGetGamePlayers.mockResolvedValue([
      {
        playerId: 'p1',
        email: 'a@b.c',
        displayName: 'Alice',
        role: 2,
        score: 0,
        isActive: true,
        isParticipating: true,
      },
    ])
    mockApi.devSetPlayerScore.mockResolvedValue({ score: 250 })

    const wrapper = mount(DevPlayerSwitcher, { ...withI18n() })
    await wrapper.find('.dev-switcher__toggle').trigger('click')
    await wrapper.find('#dev-quick-game-id').setValue('g1')
    await flushPromises()

    await wrapper.find('#dev-scenario-player').setValue('p1')
    await wrapper.find('#dev-scenario-score').setValue('250')
    await wrapper.find('#dev-set-score-button').trigger('click')
    await flushPromises()

    expect(mockApi.devSetPlayerScore).toHaveBeenCalledWith('g1', 'p1', 250)
    expect(wrapper.text()).toContain('Score set to 250')
  })

  it('submits a backdated tag for the current player and selected target', async () => {
    mockAuthStore.player = mockPlayer()
    mockApi.devGetGamePlayers.mockResolvedValue([
      {
        playerId: 'p1',
        email: 'a@b.c',
        displayName: 'Alice',
        role: 2,
        score: 0,
        isActive: true,
        isParticipating: true,
      },
      {
        playerId: 'p2',
        email: 'b@b.c',
        displayName: 'Bob',
        role: 0,
        score: 0,
        isActive: true,
        isParticipating: true,
      },
    ])
    mockApi.devBackdatedTag.mockResolvedValue({ id: 't1', status: 1 })

    const wrapper = mount(DevPlayerSwitcher, { ...withI18n() })
    await wrapper.find('.dev-switcher__toggle').trigger('click')
    await wrapper.find('#dev-quick-game-id').setValue('g1')
    await flushPromises()

    await wrapper.find('#dev-backdated-target').setValue('p2')
    await wrapper.find('#dev-backdated-hours').setValue('5')
    const before = Date.now()
    await wrapper.find('#dev-backdated-tag-button').trigger('click')
    await flushPromises()

    expect(mockApi.devBackdatedTag).toHaveBeenCalledTimes(1)
    expect(mockApi.devBackdatedTag).toHaveBeenCalledWith(
      'g1',
      expect.objectContaining({ hunterId: 'p1', targetId: 'p2' }),
    )
    const body = mockApi.devBackdatedTag.mock.calls[0][1] as {
      submittedAt: string
      resolvedAt: string
    }
    const submitted = Date.parse(body.submittedAt)
    const resolved = Date.parse(body.resolvedAt)
    expect(Math.abs(before - 5 * 60 * 60 * 1000 - submitted)).toBeLessThan(5000)
    expect(resolved - submitted).toBe(60 * 1000)
    expect(wrapper.text()).toContain('Backdated tag confirmed')
  })

  it('sets the scheduled game end from hours from now', async () => {
    mockApi.devSetScheduledEnd.mockResolvedValue(undefined)

    const wrapper = mount(DevPlayerSwitcher, { ...withI18n() })
    await wrapper.find('.dev-switcher__toggle').trigger('click')
    await wrapper.find('#dev-quick-game-id').setValue('g1')
    await flushPromises()

    await wrapper.find('#dev-end-hours').setValue('2')
    const before = Date.now()
    await wrapper.find('#dev-set-game-end-button').trigger('click')
    await flushPromises()

    expect(mockApi.devSetScheduledEnd).toHaveBeenCalledTimes(1)
    expect(mockApi.devSetScheduledEnd.mock.calls[0][0]).toBe('g1')
    const endsAt = Date.parse(mockApi.devSetScheduledEnd.mock.calls[0][1] as string)
    expect(Math.abs(before + 2 * 60 * 60 * 1000 - endsAt)).toBeLessThan(5000)
    expect(wrapper.text()).toContain('Game end time updated')
  })

  it('forces an assignment and reports a pending grudge offer', async () => {
    mockApi.devGetGamePlayers.mockResolvedValue([
      {
        playerId: 'p1',
        email: 'a@b.c',
        displayName: 'Alice',
        role: 2,
        score: 0,
        isActive: true,
        isParticipating: true,
      },
    ])
    mockApi.devForceAssignment.mockResolvedValue({
      assignment: { id: 'a1' },
      grudgeOffer: null,
    })

    const wrapper = mount(DevPlayerSwitcher, { ...withI18n() })
    await wrapper.find('.dev-switcher__toggle').trigger('click')
    await wrapper.find('#dev-quick-game-id').setValue('g1')
    await flushPromises()
    await wrapper.find('#dev-scenario-player').setValue('p1')
    await wrapper.find('#dev-force-assignment-button').trigger('click')
    await flushPromises()

    expect(mockApi.devForceAssignment).toHaveBeenCalledWith('g1', 'p1')
    expect(wrapper.text()).toContain('Assignment forced')

    mockApi.devForceAssignment.mockResolvedValue({
      assignment: null,
      grudgeOffer: {
        candidates: [{ id: 'p2', displayName: 'Bob', lastTaggedAt: '2024-01-01T00:00:00Z' }],
        offeredAt: '2024-01-01T00:00:00Z',
        expiresAt: '2024-01-02T00:00:00Z',
      },
    })
    await wrapper.find('#dev-force-assignment-button').trigger('click')
    await flushPromises()

    expect(wrapper.text()).toContain('Revenge offer pending for Bob')
  })
})
