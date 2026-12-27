import { describe, it, expect, beforeEach, vi } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { defineComponent, ref } from 'vue'

import { clearToasts, useToast } from '@/composables/useToast'
import { useSafeTime } from '@/composables/useSafeTime'
import AssignmentView from '@/views/AssignmentView.vue'
import { useAssignmentStore, useTagStore } from '@/stores'
import {
  GameStatus,
  TagStatus,
  type AssignmentDto,
  type GameDto,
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
    submitTag: vi.fn(),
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

beforeEach(() => {
  setActivePinia(createPinia())
  vi.clearAllMocks()
  clearToasts()

  vi.mocked(api.getGame).mockResolvedValue(makeGame())
  vi.mocked(api.getPendingOutgoingTag).mockResolvedValue(null)
  vi.mocked(api.getNextAssignmentAvailability).mockResolvedValue(futureAvailability())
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

  it('anchors the reroll action to the bottom of the assignment block', async () => {
    vi.mocked(api.getMyAssignment).mockResolvedValue(makeAssignment())

    const wrapper = await mountView()
    const assignment = wrapper.find('.assignment')
    const rerollAction = assignment.find('.reroll-action')

    expect(rerollAction.exists()).toBe(true)
    expect(rerollAction.find('button').text()).toContain('Reroll conditions')
    // The reroll action is the last element of the block, below the leaderboard button
    expect(assignment.element.lastElementChild).toBe(rerollAction.element)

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
})
