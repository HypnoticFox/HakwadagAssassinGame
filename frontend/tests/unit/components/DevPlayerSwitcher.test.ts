import { describe, it, expect, beforeEach, vi } from 'vitest'
import { mount, flushPromises, type VueWrapper } from '@vue/test-utils'
import { readFileSync } from 'node:fs'
import { resolve } from 'node:path'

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
      devSetGameStart: vi.fn(),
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

function mockAssignments() {
  return [
    {
      id: 'a1',
      hunterId: 'p1',
      hunterName: 'Alice',
      targetId: 'p2',
      targetName: 'Bob',
      status: 0,
      assignedAt: '2024-01-01T00:00:00Z',
      conditions: [
        { id: 'c1', type: 1, description: 'Alone' },
        { id: 'c2', type: 0, description: 'With Carol' },
      ],
    },
    {
      id: 'a2',
      hunterId: 'p2',
      hunterName: 'Bob',
      targetId: 'p3',
      targetName: 'Carol',
      status: 0,
      assignedAt: '2024-01-02T00:00:00Z',
      conditions: [{ id: 'c3', type: 3, description: 'While drinking coffee' }],
    },
    {
      id: 'a3',
      hunterId: 'p3',
      hunterName: 'Carol',
      targetId: 'p4',
      targetName: 'Dave',
      status: 1,
      assignedAt: '2024-01-03T00:00:00Z',
      conditions: [{ id: 'c4', type: 1, description: 'Outdoors' }],
    },
    {
      id: 'a4',
      hunterId: 'p4',
      hunterName: 'Dave',
      targetId: 'p5',
      targetName: 'Eve',
      status: 2,
      assignedAt: '2024-01-04T00:00:00Z',
      conditions: [{ id: 'c5', type: 1, description: 'Indoors' }],
    },
    {
      id: 'a5',
      hunterId: 'p5',
      hunterName: 'Eve',
      targetId: 'p6',
      targetName: 'Frank',
      status: 3,
      assignedAt: '2024-01-05T00:00:00Z',
      conditions: [{ id: 'c6', type: 1, description: 'At night' }],
    },
  ]
}

function setSelectValue(id: string, value: string) {
  const select = document.body.querySelector(`#${id}`) as HTMLSelectElement
  select.value = value
  select.dispatchEvent(new Event('change'))
}

function modalFooterButtons() {
  return Array.from(document.body.querySelectorAll('.dev-switcher__modal-footer button'))
}

async function openQuickAction(wrapper: VueWrapper, index: number) {
  if (!wrapper.find('.dev-switcher__panel').exists()) {
    await wrapper.find('.dev-switcher__toggle').trigger('click')
  }
  await wrapper.find('#dev-quick-game-id').setValue('g1')
  await wrapper.findAll('.dev-switcher__quick-button')[index].trigger('click')
  await flushPromises()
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
      '#dev-set-game-start-button',
      '#dev-set-game-end-button',
      '#dev-force-assignment-button',
    ]) {
      expect(wrapper.find(selector).attributes('disabled')).toBeDefined()
    }
  })

  it('groups the mechanics under three titled sub-groups with score and force assignment sharing one player', async () => {
    const wrapper = mount(DevPlayerSwitcher, { ...withI18n() })
    await wrapper.find('.dev-switcher__toggle').trigger('click')

    const groups = wrapper.findAll('.dev-switcher__group')
    expect(groups).toHaveLength(3)
    expect(groups.map((group) => group.find('.dev-switcher__group-title').text())).toEqual([
      'Player actions',
      'Backdated tag',
      'Game timing',
    ])

    const contents: Array<[number, string[]]> = [
      [
        0,
        [
          '#dev-scenario-player',
          '#dev-scenario-score',
          '#dev-set-score-button',
          '#dev-force-assignment-button',
        ],
      ],
      [1, ['#dev-backdated-target', '#dev-backdated-hours', '#dev-backdated-tag-button']],
      [
        2,
        [
          '#dev-start-hours-ago',
          '#dev-set-game-start-button',
          '#dev-end-hours',
          '#dev-set-game-end-button',
        ],
      ],
    ]
    for (const [index, selectors] of contents) {
      for (const selector of selectors) {
        expect(groups[index].find(selector).exists()).toBe(true)
      }
    }

    // Score and force assignment share the one player select in the player actions group
    expect(groups[0].findAll('select')).toHaveLength(1)
    expect(groups[0].findAll('input')).toHaveLength(1)
    expect(groups[0].find('label[for="dev-scenario-player"]').text().trim()).toBe('Player')
    expect(groups[0].find('label[for="dev-scenario-score"]').text().trim()).toBe('New score')
    expect(groups[0].text()).toContain('Force assignment')
    expect(
      wrapper.findAll('.dev-switcher__group-title').map((title) => title.text()),
    ).not.toContain('Force assignment')

    expect(groups[1].find('label[for="dev-backdated-hours"]').text().trim()).toBe(
      'Tagged this many hours ago',
    )
    expect(groups[2].find('label[for="dev-start-hours-ago"]').text().trim()).toBe(
      'Start time — hours ago',
    )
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

  it('excludes the current player from the backdated tag target options', async () => {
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

    const wrapper = mount(DevPlayerSwitcher, { ...withI18n() })
    await wrapper.find('.dev-switcher__toggle').trigger('click')
    await wrapper.find('#dev-quick-game-id').setValue('g1')
    await flushPromises()

    const select = wrapper.find('#dev-backdated-target').element as HTMLSelectElement
    const labels = Array.from(select.options).map((option) => option.textContent?.trim())
    expect(labels).not.toContain('Alice')
    expect(labels).toContain('Bob')
  })

  it('rejects a self-target in the backdated tag form without calling the API', async () => {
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

    const wrapper = mount(DevPlayerSwitcher, { ...withI18n() })
    await wrapper.find('.dev-switcher__toggle').trigger('click')
    await wrapper.find('#dev-quick-game-id').setValue('g1')
    await flushPromises()

    const select = wrapper.find('#dev-backdated-target').element as HTMLSelectElement
    const selfOption = document.createElement('option')
    selfOption.value = 'p1'
    selfOption.textContent = 'Alice'
    select.appendChild(selfOption)
    select.value = 'p1'
    select.dispatchEvent(new Event('change'))
    await flushPromises()

    await wrapper.find('#dev-backdated-tag-button').trigger('click')
    await flushPromises()

    expect(mockApi.devBackdatedTag).not.toHaveBeenCalled()
    expect(wrapper.text()).toContain('Hunter and target must be different players')
  })

  it('renders a visible label for the backdated hours input', async () => {
    mockAuthStore.player = mockPlayer()
    const wrapper = mount(DevPlayerSwitcher, { ...withI18n() })
    await wrapper.find('.dev-switcher__toggle').trigger('click')

    const label = wrapper.find('label[for="dev-backdated-hours"]')
    expect(label.exists()).toBe(true)
    expect(label.text().trim()).toBe('Tagged this many hours ago')
    expect(label.classes()).toContain('dev-switcher__label')
    expect(label.classes()).toContain('dev-switcher__label--small')
    expect(wrapper.find('#dev-backdated-hours').attributes('type')).toBe('number')
  })

  it('sets the game start time from hours ago', async () => {
    mockApi.devSetGameStart.mockResolvedValue(undefined)

    const wrapper = mount(DevPlayerSwitcher, { ...withI18n() })
    await wrapper.find('.dev-switcher__toggle').trigger('click')
    await wrapper.find('#dev-quick-game-id').setValue('g1')
    await flushPromises()

    await wrapper.find('#dev-start-hours-ago').setValue('12')
    await wrapper.find('#dev-set-game-start-button').trigger('click')
    await flushPromises()

    expect(mockApi.devSetGameStart).toHaveBeenCalledTimes(1)
    expect(mockApi.devSetGameStart).toHaveBeenCalledWith('g1', 12)
    expect(wrapper.text()).toContain('Game start time updated')
  })

  it('rejects a negative start hours-ago value without calling the API', async () => {
    const wrapper = mount(DevPlayerSwitcher, { ...withI18n() })
    await wrapper.find('.dev-switcher__toggle').trigger('click')
    await wrapper.find('#dev-quick-game-id').setValue('g1')
    await flushPromises()

    await wrapper.find('#dev-start-hours-ago').setValue('-1')
    await wrapper.find('#dev-set-game-start-button').trigger('click')
    await flushPromises()

    expect(mockApi.devSetGameStart).not.toHaveBeenCalled()
    expect(wrapper.text()).toContain('Hours ago must be zero or greater')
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

  it('renders the action button for every quick action dialog', async () => {
    mockApi.devGetGamePlayers.mockResolvedValue([])
    mockApi.devGetGameAssignments.mockResolvedValue(mockAssignments())
    mockApi.devGetGameTags.mockResolvedValue([])
    const wrapper = mount(DevPlayerSwitcher, { ...withI18n() })

    const expected: Array<[number, string]> = [
      [0, 'Submit'],
      [1, 'Confirm'],
      [2, 'Deny'],
    ]
    for (const [index, label] of expected) {
      await openQuickAction(wrapper, index)
      const labels = modalFooterButtons().map((button) => button.textContent?.trim())
      expect(labels).toContain(label)
    }

    wrapper.unmount()
  })

  it('defines the dev theme tokens for the teleported modal root', () => {
    const source = readFileSync(
      resolve(process.cwd(), 'src/components/DevPlayerSwitcher.vue'),
      'utf8',
    )
    expect(source).toMatch(
      /\.dev-switcher,\s*\.dev-switcher__modal-backdrop\s*\{[^}]*--dev-accent:/,
    )
    expect(source).toMatch(
      /\[data-theme='dark'\]\s*\.dev-switcher,\s*\[data-theme='dark'\]\s*\.dev-switcher__modal-backdrop\s*\{/,
    )
  })

  it('confirms the selected pending tag from the Confirm Tag dialog', async () => {
    mockApi.devGetGamePlayers.mockResolvedValue([])
    mockApi.devGetGameAssignments.mockResolvedValue([])
    mockApi.devGetGameTags.mockResolvedValue([
      {
        id: 't1',
        assignmentId: 'a1',
        hunterId: 'p1',
        hunterName: 'Alice',
        targetId: 'p2',
        targetName: 'Bob',
        status: 0,
        submittedAt: '2024-01-01T00:00:00Z',
      },
    ])
    mockApi.devConfirmTag.mockResolvedValue({ id: 't1', status: 1 })

    const wrapper = mount(DevPlayerSwitcher, { ...withI18n() })
    await openQuickAction(wrapper, 1)

    const confirmButton = modalFooterButtons().find(
      (button) => button.textContent?.trim() === 'Confirm',
    )
    expect(confirmButton).toBeDefined()
    expect(confirmButton?.hasAttribute('disabled')).toBe(true)

    setSelectValue('dev-resolve-tag', 't1')
    await flushPromises()

    expect(confirmButton?.hasAttribute('disabled')).toBe(false)
    confirmButton?.click()
    await flushPromises()

    expect(mockApi.devConfirmTag).toHaveBeenCalledWith('t1')
    expect(document.body.textContent).toContain('Tag confirmed')

    wrapper.unmount()
  })

  it('lists only active assignments and maps the selected condition when submitting a tag', async () => {
    mockApi.devGetGamePlayers.mockResolvedValue([])
    mockApi.devGetGameAssignments.mockResolvedValue(mockAssignments())
    mockApi.devGetGameTags.mockResolvedValue([])
    mockApi.devSubmitTag.mockResolvedValue({ id: 't1', status: 0 })

    const wrapper = mount(DevPlayerSwitcher, { ...withI18n() })
    await openQuickAction(wrapper, 0)

    const assignmentSelect = document.body.querySelector(
      '#dev-submit-assignment',
    ) as HTMLSelectElement
    const assignmentLabels = Array.from(assignmentSelect.options).map((option) =>
      option.textContent?.trim(),
    )
    expect(assignmentLabels).toContain('Alice → Bob (Active)')
    expect(assignmentLabels).toContain('Bob → Carol (Active)')
    expect(assignmentLabels).not.toContain('Carol → Dave (Completed)')
    expect(assignmentLabels).not.toContain('Dave → Eve (Voided)')
    expect(assignmentLabels).not.toContain('Eve → Frank (Target left)')

    const conditionSelect = document.body.querySelector(
      '#dev-submit-condition',
    ) as HTMLSelectElement
    expect(conditionSelect.tagName).toBe('SELECT')
    expect(conditionSelect.disabled).toBe(true)
    expect(document.body.querySelector('input#dev-submit-condition')).toBeNull()

    setSelectValue('dev-submit-assignment', 'a1')
    await flushPromises()

    expect(conditionSelect.disabled).toBe(false)
    const conditionLabels = Array.from(conditionSelect.options).map((option) =>
      option.textContent?.trim(),
    )
    expect(conditionLabels).toContain('Alone')
    expect(conditionLabels).toContain('With Carol')

    setSelectValue('dev-submit-condition', 'c2')
    await flushPromises()

    const submitButton = modalFooterButtons().find(
      (button) => button.textContent?.trim() === 'Submit',
    )
    submitButton?.click()
    await flushPromises()

    expect(mockApi.devSubmitTag).toHaveBeenCalledWith('g1', 'p1', 'a1', 'c2')
    expect(document.body.textContent).toContain('Tag submitted')

    wrapper.unmount()
  })

  it('resets the selected condition when another assignment is chosen', async () => {
    mockApi.devGetGamePlayers.mockResolvedValue([])
    mockApi.devGetGameAssignments.mockResolvedValue(mockAssignments())
    mockApi.devGetGameTags.mockResolvedValue([])

    const wrapper = mount(DevPlayerSwitcher, { ...withI18n() })
    await openQuickAction(wrapper, 0)

    setSelectValue('dev-submit-assignment', 'a1')
    await flushPromises()
    setSelectValue('dev-submit-condition', 'c2')
    await flushPromises()

    const conditionSelect = document.body.querySelector(
      '#dev-submit-condition',
    ) as HTMLSelectElement
    expect(conditionSelect.value).toBe('c2')

    setSelectValue('dev-submit-assignment', 'a2')
    await flushPromises()

    expect(conditionSelect.value).toBe('')
    const conditionLabels = Array.from(conditionSelect.options).map((option) =>
      option.textContent?.trim(),
    )
    expect(conditionLabels).toContain('While drinking coffee')
    expect(conditionLabels).not.toContain('Alone')

    wrapper.unmount()
  })
})
