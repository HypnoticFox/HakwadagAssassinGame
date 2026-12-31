import { describe, it, expect, beforeEach, vi } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { defineComponent, ref } from 'vue'

import { clearToasts, useToast } from '@/composables/useToast'
import { useSafeTime } from '@/composables/useSafeTime'
import AssignmentCooldownTimer from '@/components/AssignmentCooldownTimer.vue'
import AssignmentView from '@/views/AssignmentView.vue'
import { useAssignmentStore, useTagStore } from '@/stores'
import {
  GameStatus,
  TagStatus,
  type AssignmentDto,
  type GameDto,
  type GamePlayerDto,
  type GrudgeCandidateDto,
  type TagSubmissionDto,
} from '@/types'
import { api } from '@/api/client'
import { withI18n } from '../helpers/i18n'

vi.mock('@/api/client', () => ({
  api: {
    getGame: vi.fn(),
    getMyAssignment: vi.fn(),
    rerollConditions: vi.fn(),
    getNextAssignmentAvailability: vi.fn(),
    getPendingOutgoingTag: vi.fn(),
    getGamePlayers: vi.fn(),
    submitTag: vi.fn(),
    claimRevenge: vi.fn(),
    claimNormal: vi.fn(),
    switchToRevenge: vi.fn(),
    abandonAssignment: vi.fn(),
  },
}))

vi.mock('@/composables/useSignalR', () => ({
  useGameSignalR: vi.fn(),
}))

vi.mock('@/composables/useSafeTime', () => ({
  useSafeTime: vi.fn(),
}))

vi.mock('vue-router', () => ({
  useRoute: () => ({ params: { id: 'g1' } }),
  useRouter: () => ({ push: vi.fn() }),
}))

function makeGame(overrides: Partial<GameDto> = {}): GameDto {
  return {
    id: 'g1',
    name: 'Hunt',
    inviteCode: 'ABC',
    status: GameStatus.Active,
    createdAt: '2024-01-01T00:00:00Z',
    maxPlayers: 10,
    basePointsPerTag: 10,
    confirmationTimeout: '00:10:00',
    assignmentCooldownMinutes: 30,
    playerCount: 2,
    participantCount: 2,
    isParticipating: true,
    myRole: 0,
    safeTimeBlocks: [],
    maxRerollsPerPlayer: 2,
    comebackThresholdTags: 2,
    comebackBonusPoints: 50,
    comebackWindowHours: 12,
    revengeBonusPoints: 50,
    grudgeOfferExpiryHours: 24,
    finalStretchHours: 2,
    ...overrides,
  }
}

function makeAssignment(): AssignmentDto {
  return {
    id: 'a1',
    target: { id: 't1', displayName: 'Target' },
    conditions: [{ id: 'c1', type: 0, description: 'With someone' }],
    assignedAt: '2024-01-01T00:00:00Z',
    rerollsRemaining: 2,
    isRevenge: false,
    canSwitchToRevenge: false,
    revengeTarget: null,
  }
}

function makeRevengeAssignment(): AssignmentDto {
  return {
    ...makeAssignment(),
    target: { id: 'p9', displayName: 'Bram' },
    isRevenge: true,
  }
}

function makeSwitchableAssignment(): AssignmentDto {
  return {
    ...makeAssignment(),
    canSwitchToRevenge: true,
    revengeTarget: { id: 'p9', displayName: 'Bram' },
    revengeCandidates: [
      { id: 'p9', displayName: 'Bram', avatarUrl: null, lastTaggedAt: '2024-01-01T00:00:00Z' },
    ],
  }
}

function makeChoiceSwitchableAssignment(): AssignmentDto {
  return {
    ...makeSwitchableAssignment(),
    revengeCandidates: [
      { id: 'p9', displayName: 'Bram', avatarUrl: null, lastTaggedAt: '2024-01-01T00:00:00Z' },
      { id: 'p8', displayName: 'Noor', avatarUrl: null, lastTaggedAt: '2023-12-31T00:00:00Z' },
    ],
  }
}

function makePendingTag(): TagSubmissionDto {
  return {
    id: 'tag1',
    assignmentId: 'a1',
    hunterId: 'p1',
    targetId: 't1',
    conditionId: 'c1',
    status: TagStatus.Pending,
    submittedAt: new Date(Date.now() - 60_000).toISOString(),
  }
}

function futureAvailability() {
  return { availableAt: new Date(Date.now() + 30 * 60 * 1000).toISOString() }
}

/** An open revenge question: the backend reports the offer's expiry as availability. */
function grudgeAvailability(candidates = [makeGrudgeCandidate()]) {
  const expiresAt = new Date(Date.now() + 23 * 60 * 60 * 1000 + 14 * 60 * 1000).toISOString()
  return {
    availableAt: expiresAt,
    grudgeOffer: {
      candidates,
      offeredAt: new Date(Date.now() - 60_000).toISOString(),
      expiresAt,
    },
  }
}

function makeGrudgeCandidate(overrides: Partial<GrudgeCandidateDto> = {}): GrudgeCandidateDto {
  return {
    id: 'p9',
    displayName: 'Bram',
    lastTaggedAt: new Date(Date.now() - 2 * 60 * 60 * 1000).toISOString(),
    ...overrides,
  }
}

function makeTagger(overrides: Partial<GamePlayerDto> = {}): GamePlayerDto {
  return {
    playerId: 'p9',
    displayName: 'Bram',
    email: 'bram@example.com',
    role: 0,
    ...overrides,
  }
}

beforeEach(() => {
  setActivePinia(createPinia())
  vi.clearAllMocks()
  clearToasts()

  vi.mocked(api.getGame).mockResolvedValue(makeGame())
  vi.mocked(api.getPendingOutgoingTag).mockResolvedValue(null)
  vi.mocked(api.getNextAssignmentAvailability).mockResolvedValue(futureAvailability())
  vi.mocked(api.getGamePlayers).mockResolvedValue([])
  vi.mocked(useSafeTime).mockReturnValue({
    isInSafeTime: ref(false),
    currentBlock: ref(null),
  })
})

const ModalStub = defineComponent({
  props: { open: Boolean, title: String },
  emits: ['close'],
  template: `
    <div v-if="open" class="modal-stub">
      <h2>{{ title }}</h2>
      <slot />
      <slot name="footer" />
    </div>
  `,
})

async function mountView(locale: 'en' | 'nl' = 'en') {
  const i18nOptions = withI18n(locale)
  const wrapper = mount(AssignmentView, {
    ...i18nOptions,
    global: {
      ...i18nOptions.global,
      stubs: {
        AssignmentCooldownTimer: true,
        ConditionCard: true,
        Modal: ModalStub,
        PendingTagCountdown: true,
      },
    },
  })
  await flushPromises()
  await flushPromises()
  return wrapper
}

describe('AssignmentView.vue', () => {
  it('rerolls conditions for the current target and updates the remaining count', async () => {
    vi.mocked(api.getMyAssignment).mockResolvedValue(makeAssignment())
    vi.mocked(api.rerollConditions).mockResolvedValue({
      ...makeAssignment(),
      conditions: [{ id: 'c2', type: 0, description: 'A new condition' }],
      rerollsRemaining: 1,
    })

    const wrapper = await mountView('nl')
    const rerollButton = wrapper
      .findAll('button')
      .find((button) => button.text().includes('Voorwaarden opnieuw rollen'))
    const buttonTexts = wrapper.findAll('button').map((button) => button.text())

    expect(rerollButton).toBeDefined()
    expect(
      buttonTexts.findIndex((text) => text.includes('Voorwaarden opnieuw rollen')),
    ).toBeGreaterThan(buttonTexts.findIndex((text) => text.includes('Scorebord bekijken')))

    const rerollLabel = rerollButton!.find('.button__content .reroll-label')
    expect(rerollLabel.exists()).toBe(true)
    const refreshIcon = rerollLabel.find('svg.lucide-refresh-cw')
    expect(refreshIcon.exists()).toBe(true)
    expect(refreshIcon.attributes('width')).toBe('18')
    expect(rerollLabel.element.firstElementChild).toBe(refreshIcon.element)

    await rerollButton!.trigger('click')
    await flushPromises()

    const modal = wrapper.find('.modal-stub')
    expect(modal.exists()).toBe(true)
    expect(modal.text()).toContain('Voorwaarden opnieuw rollen?')
    expect(modal.text()).toContain(
      'Dit kost één keer opnieuw rollen (2 over). Je doel blijft hetzelfde.',
    )
    expect(api.rerollConditions).not.toHaveBeenCalled()

    const confirmButton = modal
      .findAll('button')
      .find((button) => button.text().includes('Voorwaarden opnieuw rollen'))
    expect(confirmButton).toBeDefined()
    await confirmButton!.trigger('click')
    await flushPromises()

    expect(wrapper.find('.modal-stub').exists()).toBe(false)
    expect(api.rerollConditions).toHaveBeenCalledWith('g1')
    expect(useAssignmentStore().currentAssignment?.conditions[0].description).toBe(
      'A new condition',
    )
    expect(rerollButton!.text()).toContain('1 over')
    expect(useToast().toasts.value.at(-1)).toMatchObject({
      message: 'Voorwaarden opnieuw gerold',
      type: 'success',
    })

    wrapper.unmount()
  })

  it('does not reroll when the confirmation is cancelled', async () => {
    vi.mocked(api.getMyAssignment).mockResolvedValue(makeAssignment())

    const wrapper = await mountView('nl')
    const rerollButton = wrapper
      .findAll('button')
      .find((button) => button.text().includes('Voorwaarden opnieuw rollen'))
    await rerollButton!.trigger('click')
    await flushPromises()

    const modal = wrapper.find('.modal-stub')
    expect(modal.exists()).toBe(true)
    const cancelButton = modal
      .findAll('button')
      .find((button) => button.text().includes('Annuleren'))
    expect(cancelButton).toBeDefined()
    await cancelButton!.trigger('click')
    await flushPromises()

    expect(wrapper.find('.modal-stub').exists()).toBe(false)
    expect(api.rerollConditions).not.toHaveBeenCalled()
    expect(useAssignmentStore().currentAssignment?.rerollsRemaining).toBe(2)

    wrapper.unmount()
  })

  it('anchors the reroll and abandon actions to the bottom of the assignment block', async () => {
    vi.mocked(api.getMyAssignment).mockResolvedValue(makeAssignment())

    const wrapper = await mountView()
    const assignment = wrapper.find('.assignment')
    const rerollAction = assignment.find('.reroll-action')
    const abandonAction = assignment.find('.abandon-action')

    expect(rerollAction.exists()).toBe(true)
    expect(rerollAction.find('button').text()).toContain('Reroll conditions')
    expect(abandonAction.find('button').text()).toContain('Abandon assignment')
    // Both actions sit below the leaderboard button; abandon is the very last element.
    expect(assignment.element.lastElementChild).toBe(abandonAction.element)
    expect(abandonAction.element.previousElementSibling).toBe(rerollAction.element)

    wrapper.unmount()
  })

  it('does not expose rerolling while an outgoing tag is pending', async () => {
    vi.mocked(api.getMyAssignment).mockResolvedValue(makeAssignment())
    vi.mocked(api.getPendingOutgoingTag).mockResolvedValue(makePendingTag())

    const wrapper = await mountView()

    expect(wrapper.text()).not.toContain('Reroll conditions')
    expect(api.rerollConditions).not.toHaveBeenCalled()

    wrapper.unmount()
  })

  it('loads the cooldown when the assignment disappears after a SignalR update', async () => {
    // Fresh object per request, like a real API response
    vi.mocked(api.getMyAssignment).mockImplementation(() => Promise.resolve(makeAssignment()))

    const wrapper = await mountView()
    const assignmentStore = useAssignmentStore()
    expect(assignmentStore.currentAssignment).not.toBeNull()

    // SignalR TagResolved arrives: the backend reports no active assignment
    vi.mocked(api.getMyAssignment).mockResolvedValue(null)
    await assignmentStore.loadAssignment('g1')

    await flushPromises()
    await flushPromises()

    expect(api.getNextAssignmentAvailability).toHaveBeenCalledWith('g1')
    expect(assignmentStore.currentAssignment).toBeNull()
    expect(assignmentStore.nextAvailability).not.toBeNull()

    wrapper.unmount()
  })

  it('does not loop when the same assignment is re-fetched', async () => {
    vi.mocked(api.getMyAssignment).mockImplementation(() => Promise.resolve(makeAssignment()))

    const wrapper = await mountView()
    await flushPromises()
    await flushPromises()

    // The initial mount refresh triggers one extra refresh when the assignment
    // first appears; re-fetching the identical assignment must not loop.
    expect(api.getMyAssignment).toHaveBeenCalledTimes(2)

    wrapper.unmount()
  })

  it('refreshes the assignment when the pending outgoing tag is cleared', async () => {
    vi.mocked(api.getMyAssignment).mockImplementation(() => Promise.resolve(makeAssignment()))
    vi.mocked(api.getPendingOutgoingTag).mockResolvedValue(makePendingTag())

    const wrapper = await mountView()
    const tagStore = useTagStore()
    expect(tagStore.pendingOutgoingTag).not.toBeNull()

    const callsBefore = vi.mocked(api.getMyAssignment).mock.calls.length

    // SignalR TagResolved clears the hunter's pending outgoing tag
    tagStore.clearPendingOutgoingTag()
    await flushPromises()
    await flushPromises()

    expect(vi.mocked(api.getMyAssignment).mock.calls.length).toBeGreaterThan(callsBefore)

    wrapper.unmount()
  })

  it('shows the safe time message when safe time is active', async () => {
    vi.mocked(useSafeTime).mockReturnValue({
      isInSafeTime: ref(true),
      currentBlock: ref(null),
    })
    vi.mocked(api.getGame).mockResolvedValue(
      makeGame({
        safeTimeBlocks: [
          {
            id: 'safe-1',
            startTime: '2025-06-15T22:00:00+00:00',
            endTime: '2025-06-15T06:00:00+00:00',
          },
        ],
      }),
    )
    vi.mocked(api.getMyAssignment).mockResolvedValue(makeAssignment())

    const wrapper = await mountView()
    const message = wrapper.find('.safe-time-message')

    expect(message.exists()).toBe(true)
    expect(message.text()).toContain('Safe time is active')
    expect(message.text()).toContain('Tags cannot be submitted during safe time')
    expect(wrapper.find('.target-card').exists()).toBe(false)

    wrapper.unmount()
  })

  it('shows the assignment when safe time is not active', async () => {
    vi.mocked(useSafeTime).mockReturnValue({
      isInSafeTime: ref(false),
      currentBlock: ref(null),
    })
    vi.mocked(api.getMyAssignment).mockResolvedValue(makeAssignment())

    const wrapper = await mountView()

    expect(wrapper.find('.target-card').exists()).toBe(true)
    expect(wrapper.find('.safe-time-message').exists()).toBe(false)

    wrapper.unmount()
  })

  it('does not show the safe time message when the game is not active', async () => {
    vi.mocked(useSafeTime).mockReturnValue({
      isInSafeTime: ref(true),
      currentBlock: ref(null),
    })
    vi.mocked(api.getGame).mockResolvedValue(makeGame({ status: GameStatus.NotStarted }))

    const wrapper = await mountView()

    expect(wrapper.find('.safe-time-message').exists()).toBe(false)

    wrapper.unmount()
  })

  describe('revenge question', () => {
    it('replaces the cooldown with the tagger, the question and the ticking expiry', async () => {
      vi.mocked(api.getMyAssignment).mockResolvedValue(null)
      vi.mocked(api.getNextAssignmentAvailability).mockResolvedValue(grudgeAvailability())

      const wrapper = await mountView()
      const card = wrapper.find('.grudge-card')

      expect(card.exists()).toBe(true)
      expect(card.text()).toContain('Bram tagged you.')
      expect(card.text()).toContain('Do you want revenge?')
      expect(card.text()).toContain('+50 bonus points for completing this revenge.')
      expect(card.text()).toContain('Claim revenge on Bram')
      expect(card.text()).toContain('Skip — normal assignment')
      expect(card.text()).toMatch(/Offer expires in \d+h \d+m/)
      expect(card.text()).toContain("otherwise you'll get a normal assignment.")
      expect(card.find('svg.lucide-swords').exists()).toBe(true)
      expect(wrapper.findComponent(AssignmentCooldownTimer).exists()).toBe(false)

      wrapper.unmount()
    })

    it('claims revenge on the tagger', async () => {
      const assignment = makeRevengeAssignment()
      let claimed = false
      vi.mocked(api.getMyAssignment).mockImplementation(() =>
        Promise.resolve(claimed ? assignment : null),
      )
      vi.mocked(api.getNextAssignmentAvailability).mockResolvedValue(grudgeAvailability())
      vi.mocked(api.claimRevenge).mockImplementation(() => {
        claimed = true
        return Promise.resolve(assignment)
      })

      const wrapper = await mountView()
      const claimButton = wrapper
        .findAll('.grudge-actions button')
        .find((button) => button.text().includes('Claim revenge on Bram'))
      expect(claimButton).toBeDefined()

      await claimButton!.trigger('click')
      await flushPromises()

      expect(api.claimRevenge).toHaveBeenCalledWith('g1', undefined)
      expect(api.claimNormal).not.toHaveBeenCalled()
      expect(wrapper.find('.grudge-card').exists()).toBe(false)
      expect(wrapper.find('.target-name').text()).toBe('Bram')
      expect(useAssignmentStore().currentAssignment?.isRevenge).toBe(true)

      wrapper.unmount()
    })

    it('skips revenge for a normal assignment', async () => {
      const assignment = makeAssignment()
      let claimed = false
      vi.mocked(api.getMyAssignment).mockImplementation(() =>
        Promise.resolve(claimed ? assignment : null),
      )
      vi.mocked(api.getNextAssignmentAvailability).mockResolvedValue(grudgeAvailability())
      vi.mocked(api.claimNormal).mockImplementation(() => {
        claimed = true
        return Promise.resolve(assignment)
      })

      const wrapper = await mountView()
      const skipButton = wrapper
        .findAll('.grudge-actions button')
        .find((button) => button.text().includes('Skip — normal assignment'))
      expect(skipButton).toBeDefined()

      await skipButton!.trigger('click')
      await flushPromises()

      expect(api.claimNormal).toHaveBeenCalledWith('g1')
      expect(api.claimRevenge).not.toHaveBeenCalled()
      expect(wrapper.find('.grudge-card').exists()).toBe(false)
      expect(wrapper.find('.target-name').text()).toBe('Target')
      expect(useAssignmentStore().currentAssignment?.isRevenge).toBe(false)

      wrapper.unmount()
    })

    it('shows the tagger avatar when the player list has one', async () => {
      vi.mocked(api.getMyAssignment).mockResolvedValue(null)
      vi.mocked(api.getNextAssignmentAvailability).mockResolvedValue(grudgeAvailability())
      vi.mocked(api.getGamePlayers).mockResolvedValue([
        makeTagger({ avatarUrl: 'https://example.com/bram.png' }),
      ])

      const wrapper = await mountView()
      await flushPromises()

      expect(api.getGamePlayers).toHaveBeenCalledWith('g1')
      expect(wrapper.find('.grudge-avatar img').attributes('src')).toBe(
        'https://example.com/bram.png',
      )

      wrapper.unmount()
    })

    it('falls back to the cooldown when there is no offer', async () => {
      vi.mocked(api.getMyAssignment).mockResolvedValue(null)

      const wrapper = await mountView()

      expect(wrapper.find('.grudge-card').exists()).toBe(false)
      expect(wrapper.findComponent(AssignmentCooldownTimer).exists()).toBe(true)

      wrapper.unmount()
    })

    it('falls back to the cooldown when the offer has no candidates', async () => {
      vi.mocked(api.getMyAssignment).mockResolvedValue(null)
      vi.mocked(api.getNextAssignmentAvailability).mockResolvedValue(grudgeAvailability([]))

      const wrapper = await mountView()

      expect(wrapper.find('.grudge-card').exists()).toBe(false)
      expect(wrapper.findComponent(AssignmentCooldownTimer).exists()).toBe(true)

      wrapper.unmount()
    })

    it('offers a choice when several taggers owe a tag', async () => {
      vi.mocked(api.getMyAssignment).mockResolvedValue(null)
      vi.mocked(api.getNextAssignmentAvailability).mockResolvedValue(
        grudgeAvailability([
          makeGrudgeCandidate(),
          makeGrudgeCandidate({ id: 'p8', displayName: 'Noor' }),
        ]),
      )

      const wrapper = await mountView()
      const card = wrapper.find('.grudge-card')
      const rows = card.findAll('.candidate-row')

      expect(rows).toHaveLength(2)
      expect(card.text()).toContain("Who's paying for it?")
      expect(card.text()).not.toContain('Bram tagged you.')
      expect(rows[0].attributes('aria-pressed')).toBe('true')
      expect(rows[1].attributes('aria-pressed')).toBe('false')

      wrapper.unmount()
    })

    it('claims revenge on the candidate the hunter picks', async () => {
      const assignment = makeRevengeAssignment()
      let claimed = false
      vi.mocked(api.getMyAssignment).mockImplementation(() =>
        Promise.resolve(claimed ? assignment : null),
      )
      vi.mocked(api.getNextAssignmentAvailability).mockResolvedValue(
        grudgeAvailability([
          makeGrudgeCandidate(),
          makeGrudgeCandidate({ id: 'p8', displayName: 'Noor' }),
        ]),
      )
      vi.mocked(api.claimRevenge).mockImplementation(() => {
        claimed = true
        return Promise.resolve(assignment)
      })

      const wrapper = await mountView()
      await wrapper.findAll('.candidate-row')[1].trigger('click')
      await flushPromises()

      const claimButton = wrapper
        .findAll('.grudge-actions button')
        .find((button) => button.text().includes('Claim revenge on Noor'))
      expect(claimButton).toBeDefined()

      await claimButton!.trigger('click')
      await flushPromises()

      expect(api.claimRevenge).toHaveBeenCalledWith('g1', 'p8')
      expect(api.claimNormal).not.toHaveBeenCalled()
      expect(wrapper.find('.grudge-card').exists()).toBe(false)

      wrapper.unmount()
    })

    it('resolves candidate avatars from the player list', async () => {
      vi.mocked(api.getMyAssignment).mockResolvedValue(null)
      vi.mocked(api.getNextAssignmentAvailability).mockResolvedValue(
        grudgeAvailability([
          makeGrudgeCandidate(),
          makeGrudgeCandidate({ id: 'p8', displayName: 'Noor' }),
        ]),
      )
      vi.mocked(api.getGamePlayers).mockResolvedValue([
        makeTagger({ avatarUrl: 'https://example.com/bram.png' }),
        makeTagger({ playerId: 'p8', displayName: 'Noor', email: 'noor@example.com' }),
      ])

      const wrapper = await mountView()
      await flushPromises()
      const rows = wrapper.findAll('.candidate-row')

      expect(rows[0].find('.candidate-avatar img').attributes('src')).toBe(
        'https://example.com/bram.png',
      )
      expect(rows[1].find('.candidate-avatar img').exists()).toBe(false)
      expect(rows[1].find('.candidate-avatar').text()).toBe('N')

      wrapper.unmount()
    })
  })

  describe('switch to revenge', () => {
    it('offers the switch under the target card with the real bonus', async () => {
      vi.mocked(api.getMyAssignment).mockResolvedValue(makeSwitchableAssignment())

      const wrapper = await mountView()
      const action = wrapper.find('.revenge-switch-action')

      expect(action.exists()).toBe(true)
      expect(action.text()).toContain('Switch to revenge on Bram')
      expect(action.text()).toContain('(+50 bonus points)')
      expect(action.find('svg.lucide-swords').exists()).toBe(true)
      expect(wrapper.find('.target-card').element.nextElementSibling).toBe(action.element)

      wrapper.unmount()
    })

    it('does not offer the switch when the assignment cannot switch', async () => {
      vi.mocked(api.getMyAssignment).mockResolvedValue(makeAssignment())

      const wrapper = await mountView()

      expect(wrapper.find('.revenge-switch-action').exists()).toBe(false)
      expect(wrapper.find('.revenge-chip').exists()).toBe(false)

      wrapper.unmount()
    })

    it('guards the switch behind a one-way confirmation', async () => {
      vi.mocked(api.getMyAssignment).mockResolvedValue(makeSwitchableAssignment())

      const wrapper = await mountView()
      await wrapper.find('.revenge-switch').trigger('click')
      await flushPromises()

      const modal = wrapper.find('.modal-stub')
      expect(modal.text()).toContain('Switch to revenge?')
      expect(modal.text()).toContain('This re-targets your assignment to Bram.')
      expect(modal.text()).toContain("You can't switch back")
      expect(api.switchToRevenge).not.toHaveBeenCalled()

      const cancelButton = modal
        .findAll('button')
        .find((button) => button.text().includes('Cancel'))
      expect(cancelButton).toBeDefined()
      await cancelButton!.trigger('click')
      await flushPromises()

      expect(wrapper.find('.modal-stub').exists()).toBe(false)
      expect(api.switchToRevenge).not.toHaveBeenCalled()

      wrapper.unmount()
    })

    it('switches to revenge after confirming', async () => {
      vi.mocked(api.getMyAssignment).mockResolvedValue(makeSwitchableAssignment())
      vi.mocked(api.switchToRevenge).mockResolvedValue(makeRevengeAssignment())

      const wrapper = await mountView()
      await wrapper.find('.revenge-switch').trigger('click')
      await flushPromises()

      const confirmButton = wrapper
        .find('.modal-stub')
        .findAll('button')
        .find((button) => button.text().includes('Switch to revenge'))
      expect(confirmButton).toBeDefined()
      await confirmButton!.trigger('click')
      await flushPromises()

      expect(api.switchToRevenge).toHaveBeenCalledWith('g1', undefined)
      expect(wrapper.find('.modal-stub').exists()).toBe(false)
      expect(wrapper.find('.revenge-switch-action').exists()).toBe(false)
      expect(wrapper.find('.target-name').text()).toBe('Bram')
      expect(useToast().toasts.value.at(-1)).toMatchObject({
        message: 'Assignment switched to revenge',
        type: 'success',
      })

      wrapper.unmount()
    })

    it('keeps the single-name confirmation for one candidate', async () => {
      vi.mocked(api.getMyAssignment).mockResolvedValue(makeSwitchableAssignment())

      const wrapper = await mountView()
      await wrapper.find('.revenge-switch').trigger('click')
      await flushPromises()

      const modal = wrapper.find('.modal-stub')
      expect(modal.find('.candidate-list').exists()).toBe(false)
      expect(modal.text()).toContain('This re-targets your assignment to Bram.')

      wrapper.unmount()
    })

    it('keeps the switch button generic when there is a choice to make', async () => {
      vi.mocked(api.getMyAssignment).mockResolvedValue(makeChoiceSwitchableAssignment())

      const wrapper = await mountView()
      const action = wrapper.find('.revenge-switch-action')

      expect(action.text()).toContain('Switch to revenge')
      expect(action.text()).toContain('(+50 bonus points)')
      expect(action.text()).not.toContain('on Bram')

      wrapper.unmount()
    })

    it('switches to the tagger the hunter picks from the confirmation', async () => {
      vi.mocked(api.getMyAssignment).mockResolvedValue(makeChoiceSwitchableAssignment())
      vi.mocked(api.switchToRevenge).mockResolvedValue(makeRevengeAssignment())

      const wrapper = await mountView()
      await wrapper.find('.revenge-switch').trigger('click')
      await flushPromises()

      const modal = wrapper.find('.modal-stub')
      const rows = modal.findAll('.candidate-row')
      expect(rows).toHaveLength(2)
      expect(rows[0].attributes('aria-pressed')).toBe('true')
      expect(modal.text()).toContain('This re-targets your assignment to Bram.')
      expect(api.switchToRevenge).not.toHaveBeenCalled()

      await rows[1].trigger('click')
      await flushPromises()

      expect(modal.findAll('.candidate-row')[1].attributes('aria-pressed')).toBe('true')
      expect(modal.text()).toContain('This re-targets your assignment to Noor.')
      expect(modal.text()).toContain("You can't switch back")

      const confirmButton = modal
        .findAll('button')
        .find((button) => button.text() === 'Switch to revenge')
      expect(confirmButton).toBeDefined()
      await confirmButton!.trigger('click')
      await flushPromises()

      expect(api.switchToRevenge).toHaveBeenCalledWith('g1', 'p8')
      expect(wrapper.find('.modal-stub').exists()).toBe(false)

      wrapper.unmount()
    })

    it('marks a revenge assignment with a chip next to the target name', async () => {
      vi.mocked(api.getMyAssignment).mockResolvedValue(makeRevengeAssignment())

      const wrapper = await mountView()
      const heading = wrapper.find('.target-heading')
      const chip = heading.find('.revenge-chip')

      expect(chip.exists()).toBe(true)
      expect(chip.text()).toBe('Revenge')
      expect(chip.find('svg.lucide-swords').exists()).toBe(true)
      expect(heading.find('.target-name').text()).toBe('Bram')

      wrapper.unmount()
    })
  })

  describe('abandon assignment', () => {
    it('renders the abandon action and gates it behind a confirmation', async () => {
      vi.mocked(api.getMyAssignment).mockResolvedValue(makeAssignment())

      const wrapper = await mountView()
      const abandonButton = wrapper
        .findAll('button')
        .find((button) => button.text().includes('Abandon assignment'))

      expect(abandonButton).toBeDefined()
      await abandonButton!.trigger('click')
      await flushPromises()

      const modal = wrapper.find('.modal-stub')
      expect(modal.exists()).toBe(true)
      expect(modal.text()).toContain('Abandon assignment?')
      expect(modal.text()).toContain('Abandoning gives up this assignment for good.')
      expect(api.abandonAssignment).not.toHaveBeenCalled()

      wrapper.unmount()
    })

    it('abandons after confirming and shows the cooldown', async () => {
      let hasAssignment = true
      vi.mocked(api.getMyAssignment).mockImplementation(() =>
        Promise.resolve(hasAssignment ? makeAssignment() : null),
      )
      vi.mocked(api.abandonAssignment).mockImplementation(() => {
        hasAssignment = false
        return Promise.resolve(undefined)
      })
      vi.mocked(api.getNextAssignmentAvailability).mockResolvedValue(futureAvailability())

      const wrapper = await mountView()
      const abandonButton = wrapper
        .findAll('button')
        .find((button) => button.text().includes('Abandon assignment'))
      await abandonButton!.trigger('click')
      await flushPromises()

      const confirmButton = wrapper
        .find('.modal-stub')
        .findAll('button')
        .find((button) => button.text().includes('Abandon assignment'))
      await confirmButton!.trigger('click')
      await flushPromises()
      await flushPromises()

      expect(api.abandonAssignment).toHaveBeenCalledWith('g1')
      expect(wrapper.find('.modal-stub').exists()).toBe(false)
      expect(useAssignmentStore().currentAssignment).toBeNull()
      expect(useAssignmentStore().nextAvailability).not.toBeNull()
      expect(useToast().toasts.value.at(-1)).toMatchObject({
        message: 'Assignment abandoned',
        type: 'success',
      })

      wrapper.unmount()
    })
  })
})
