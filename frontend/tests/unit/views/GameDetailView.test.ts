import { beforeEach, describe, expect, it, vi } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { ref } from 'vue'

import { api } from '@/api/client'
import { clearToasts } from '@/composables/useToast'
import { useSafeTime } from '@/composables/useSafeTime'
import Modal from '@/components/Modal.vue'
import GameDetailView from '@/views/GameDetailView.vue'
import {
  FeedEventType,
  GameRole,
  GameStatus,
  type FeedEntryDto,
  type FeedPageDto,
  type GameDto,
} from '@/types'
import { withI18n } from '../helpers/i18n'

vi.mock('@/api/client', () => ({
  api: {
    getToken: vi.fn(() => null),
    getGame: vi.fn(),
    getLeaderboard: vi.fn(),
    getFeed: vi.fn(),
    endGame: vi.fn(),
    leaveGame: vi.fn(),
  },
}))

vi.mock('@/composables/useSignalR', () => ({
  useGameSignalR: vi.fn(),
}))

vi.mock('@/composables/useSafeTime', () => ({
  useSafeTime: vi.fn(),
  formatTimeOfDay: vi.fn((iso: string) => {
    const date = new Date(iso)
    return `${String(date.getHours()).padStart(2, '0')}:${String(date.getMinutes()).padStart(2, '0')}`
  }),
}))

vi.mock('vue-router', () => ({
  useRoute: () => ({ params: { id: 'g1' } }),
  useRouter: () => ({ push: vi.fn() }),
}))

function makeGame(overrides: Partial<GameDto> = {}): GameDto {
  return {
    id: 'g1',
    name: 'Test Game',
    inviteCode: 'ABC123',
    status: GameStatus.Active,
    createdAt: '2024-01-01T00:00:00Z',
    maxPlayers: 10,
    basePointsPerTag: 100,
    confirmationTimeout: '00:05:00',
    assignmentCooldownMinutes: 30,
    playerCount: 5,
    participantCount: 4,
    isParticipating: true,
    myRole: 0,
    safeTimeBlocks: [],
    maxRerollsPerPlayer: 2,
    ...overrides,
  }
}

function makeFeedEntry(overrides: Partial<FeedEntryDto> = {}): FeedEntryDto {
  return {
    id: 'entry-1',
    type: FeedEventType.TagConfirmed,
    text: 'Ana tagged Tom',
    createdAt: new Date().toISOString(),
    actorPlayerId: 'p1',
    targetPlayerId: 'p2',
    ...overrides,
  }
}

function minutesAgo(minutes: number): string {
  return new Date(Date.now() - minutes * 60_000).toISOString()
}

beforeEach(() => {
  setActivePinia(createPinia())
  vi.clearAllMocks()
  clearToasts()

  vi.mocked(api.getGame).mockResolvedValue(makeGame())
  vi.mocked(api.getLeaderboard).mockResolvedValue([])
  vi.mocked(api.getFeed).mockResolvedValue({ entries: [], hasMore: false })
  vi.mocked(useSafeTime).mockReturnValue({
    isInSafeTime: ref(false),
    currentBlock: ref(null),
  })
})

async function mountView() {
  const i18nOptions = withI18n()
  const wrapper = mount(GameDetailView, {
    ...i18nOptions,
    global: {
      ...i18nOptions.global,
      stubs: {
        Input: true,
      },
    },
  })
  await flushPromises()
  return wrapper
}

describe('GameDetailView.vue', () => {
  it('shows the safe time banner when safe time is active and the game is active', async () => {
    vi.mocked(useSafeTime).mockReturnValue({
      isInSafeTime: ref(true),
      currentBlock: ref({
        id: 'safe-1',
        startTime: '2025-06-15T22:00:00+00:00',
        endTime: '2025-06-15T06:00:00+00:00',
      }),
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

    const wrapper = await mountView()
    const banner = wrapper.find('.safe-time-banner')

    expect(banner.exists()).toBe(true)
    const expectedEnd = new Date('2025-06-15T06:00:00+00:00')
    const expectedEndText = `${String(expectedEnd.getHours()).padStart(2, '0')}:${String(expectedEnd.getMinutes()).padStart(2, '0')}`
    expect(banner.text()).toContain(`Safe time is active until ${expectedEndText}`)

    wrapper.unmount()
  })

  it('does not show the safe time banner when safe time is not active', async () => {
    vi.mocked(useSafeTime).mockReturnValue({
      isInSafeTime: ref(false),
      currentBlock: ref(null),
    })

    const wrapper = await mountView()

    expect(wrapper.find('.safe-time-banner').exists()).toBe(false)

    wrapper.unmount()
  })

  it('does not show the safe time banner when the game is not active', async () => {
    vi.mocked(useSafeTime).mockReturnValue({
      isInSafeTime: ref(true),
      currentBlock: ref({
        id: 'safe-1',
        startTime: '2025-06-15T22:00:00+00:00',
        endTime: '2025-06-15T06:00:00+00:00',
      }),
    })
    vi.mocked(api.getGame).mockResolvedValue(makeGame({ status: GameStatus.NotStarted }))

    const wrapper = await mountView()

    expect(wrapper.find('.safe-time-banner').exists()).toBe(false)

    wrapper.unmount()
  })

  it('disables the assignment button when safe time is active', async () => {
    vi.mocked(useSafeTime).mockReturnValue({
      isInSafeTime: ref(true),
      currentBlock: ref({
        id: 'safe-1',
        startTime: '2025-06-15T22:00:00+00:00',
        endTime: '2025-06-15T06:00:00+00:00',
      }),
    })

    const wrapper = await mountView()
    const assignmentButton = wrapper.find('.assignment-button')

    expect(assignmentButton.exists()).toBe(true)
    expect(assignmentButton.attributes('disabled')).toBeDefined()

    wrapper.unmount()
  })

  describe('End game confirmation', () => {
    it('places the End Game button at the bottom, not in the header', async () => {
      vi.mocked(api.getGame).mockResolvedValue(
        makeGame({ myRole: GameRole.Creator, status: GameStatus.Active }),
      )

      const wrapper = await mountView()

      const endGameSection = wrapper.find('.end-game-action')
      expect(endGameSection.exists()).toBe(true)
      expect(endGameSection.text()).toContain('End game')
      expect(wrapper.find('.game-actions').text()).not.toContain('End game')

      wrapper.unmount()
    })

    it('does not show the End Game button for non-admins', async () => {
      vi.mocked(api.getGame).mockResolvedValue(
        makeGame({ myRole: GameRole.Player, status: GameStatus.Active }),
      )

      const wrapper = await mountView()

      expect(wrapper.find('.end-game-action').exists()).toBe(false)

      wrapper.unmount()
    })

    it('opens a confirmation modal instead of ending the game immediately', async () => {
      vi.mocked(api.getGame).mockResolvedValue(
        makeGame({ myRole: GameRole.Creator, status: GameStatus.Active }),
      )

      const wrapper = await mountView()

      await wrapper.find('.end-game-action button').trigger('click')
      await flushPromises()

      const modal = wrapper.findComponent(Modal)
      expect(modal.props('open')).toBe(true)
      expect(api.endGame).not.toHaveBeenCalled()

      wrapper.unmount()
    })

    it('calls endGame when the confirm button is clicked', async () => {
      vi.mocked(api.getGame).mockResolvedValue(
        makeGame({ myRole: GameRole.Creator, status: GameStatus.Active }),
      )
      vi.mocked(api.endGame).mockResolvedValue(
        makeGame({ myRole: GameRole.Creator, status: GameStatus.Ended }),
      )

      const wrapper = await mountView()

      await wrapper.find('.end-game-action button').trigger('click')
      await flushPromises()

      const footerButtons = document.body.querySelectorAll('.modal-footer button')
      expect(footerButtons).toHaveLength(2)
      ;(footerButtons[1] as HTMLElement).click()
      await flushPromises()

      expect(api.endGame).toHaveBeenCalledWith('g1')

      wrapper.unmount()
    })

    it('does not call endGame when the cancel button is clicked', async () => {
      vi.mocked(api.getGame).mockResolvedValue(
        makeGame({ myRole: GameRole.Creator, status: GameStatus.Active }),
      )

      const wrapper = await mountView()

      await wrapper.find('.end-game-action button').trigger('click')
      await flushPromises()

      const footerButtons = document.body.querySelectorAll('.modal-footer button')
      expect(footerButtons).toHaveLength(2)
      ;(footerButtons[0] as HTMLElement).click()
      await flushPromises()

      expect(api.endGame).not.toHaveBeenCalled()

      wrapper.unmount()
    })
  })

  describe('Leave button visibility', () => {
    it('shows the Leave button when the game is active and participating', async () => {
      vi.mocked(api.getGame).mockResolvedValue(
        makeGame({ myRole: GameRole.Player, status: GameStatus.Active, isParticipating: true }),
      )

      const wrapper = await mountView()

      expect(wrapper.find('.leave-section').exists()).toBe(true)
      expect(wrapper.find('.leave-section').text()).toContain('Leave game')

      wrapper.unmount()
    })

    it('does not show the Leave button when the game has not started', async () => {
      vi.mocked(api.getGame).mockResolvedValue(
        makeGame({ myRole: GameRole.Player, status: GameStatus.NotStarted }),
      )

      const wrapper = await mountView()

      expect(wrapper.find('.leave-section').exists()).toBe(false)

      wrapper.unmount()
    })

    it('does not show the Leave button when the game has ended', async () => {
      vi.mocked(api.getGame).mockResolvedValue(
        makeGame({ myRole: GameRole.Player, status: GameStatus.Ended }),
      )

      const wrapper = await mountView()

      expect(wrapper.find('.leave-section').exists()).toBe(false)

      wrapper.unmount()
    })
  })

  describe('Leave game confirmation', () => {
    it('opens a confirmation modal instead of leaving immediately', async () => {
      vi.mocked(api.getGame).mockResolvedValue(
        makeGame({ myRole: GameRole.Player, status: GameStatus.Active, isParticipating: true }),
      )

      const wrapper = await mountView()

      await wrapper.find('.leave-section button').trigger('click')
      await flushPromises()

      const modals = wrapper.findAllComponents(Modal)
      const openModal = modals.find((m) => m.props('open') === true)
      expect(openModal).toBeDefined()
      expect(api.leaveGame).not.toHaveBeenCalled()

      wrapper.unmount()
    })

    it('calls leaveGame when the confirm button is clicked', async () => {
      vi.mocked(api.getGame).mockResolvedValue(
        makeGame({ myRole: GameRole.Player, status: GameStatus.Active, isParticipating: true }),
      )
      vi.mocked(api.leaveGame).mockResolvedValue(undefined)

      const wrapper = await mountView()

      await wrapper.find('.leave-section button').trigger('click')
      await flushPromises()

      const footerButtons = document.body.querySelectorAll('.modal-footer button')
      expect(footerButtons).toHaveLength(2)
      ;(footerButtons[1] as HTMLElement).click()
      await flushPromises()

      expect(api.leaveGame).toHaveBeenCalledWith('g1')

      wrapper.unmount()
    })

    it('does not call leaveGame when the cancel button is clicked', async () => {
      vi.mocked(api.getGame).mockResolvedValue(
        makeGame({ myRole: GameRole.Player, status: GameStatus.Active, isParticipating: true }),
      )

      const wrapper = await mountView()

      await wrapper.find('.leave-section button').trigger('click')
      await flushPromises()

      const footerButtons = document.body.querySelectorAll('.modal-footer button')
      expect(footerButtons).toHaveLength(2)
      ;(footerButtons[0] as HTMLElement).click()
      await flushPromises()

      expect(api.leaveGame).not.toHaveBeenCalled()

      wrapper.unmount()
    })
  })

  describe('Recent activity feed', () => {
    it('renders entries newest first with their story text and event styling', async () => {
      vi.mocked(api.getFeed).mockResolvedValue({
        entries: [
          makeFeedEntry({
            id: 'entry-3',
            type: FeedEventType.LeadChange,
            text: 'Ana took the lead from Tom',
          }),
          makeFeedEntry({
            id: 'entry-2',
            type: FeedEventType.TagDenied,
            text: 'Denied! Someone tried to tag Tom',
            actorPlayerId: null,
          }),
          makeFeedEntry({ id: 'entry-1', type: FeedEventType.TagConfirmed }),
        ],
        hasMore: false,
      })

      const wrapper = await mountView()

      expect(wrapper.find('.feed h2').text()).toBe('Recent activity')
      const items = wrapper.findAll('.feed-item')
      expect(items.map((item) => item.find('.feed-text').text())).toEqual([
        'Ana took the lead from Tom',
        'Denied! Someone tried to tag Tom',
        'Ana tagged Tom',
      ])
      expect(items[0].classes()).toContain('feed-item--lead')
      expect(items[1].classes()).toContain('feed-item--denied')
      expect(items[2].classes()).toContain('feed-item--confirmed')

      wrapper.unmount()
    })

    it('shows a compact relative timestamp per entry', async () => {
      vi.mocked(api.getFeed).mockResolvedValue({
        entries: [
          makeFeedEntry({ id: 'entry-2', createdAt: minutesAgo(5) }),
          makeFeedEntry({ id: 'entry-1', createdAt: minutesAgo(3 * 60 + 1) }),
        ],
        hasMore: false,
      })

      const wrapper = await mountView()
      const times = wrapper.findAll('.feed-time')

      expect(times[0].text()).toBe('5m')
      expect(times[1].text()).toBe('3h')

      wrapper.unmount()
    })

    it('shows Load more when there are more pages and loads the next page', async () => {
      vi.mocked(api.getFeed).mockResolvedValue({
        entries: [makeFeedEntry({ id: 'entry-2' }), makeFeedEntry({ id: 'entry-1' })],
        hasMore: true,
      })

      const wrapper = await mountView()
      const loadMoreButton = wrapper.find('.feed-more')

      expect(loadMoreButton.exists()).toBe(true)
      expect(loadMoreButton.text()).toContain('Load more')

      await loadMoreButton.trigger('click')
      await flushPromises()

      expect(api.getFeed).toHaveBeenCalledWith('g1', 'entry-1')

      wrapper.unmount()
    })

    it('disables Load more while the next page is being fetched', async () => {
      let resolveNextPage: (page: FeedPageDto) => void = () => {}
      vi.mocked(api.getFeed)
        .mockResolvedValueOnce({
          entries: [makeFeedEntry({ id: 'entry-1' })],
          hasMore: true,
        })
        .mockImplementationOnce(
          () =>
            new Promise<FeedPageDto>((resolve) => {
              resolveNextPage = resolve
            }),
        )

      const wrapper = await mountView()
      await wrapper.find('.feed-more').trigger('click')

      expect(wrapper.find('.feed-more').attributes('disabled')).toBeDefined()

      resolveNextPage({ entries: [], hasMore: false })
      await flushPromises()

      expect(wrapper.find('.feed-more').exists()).toBe(false)

      wrapper.unmount()
    })

    it('hides Load more when there are no more pages', async () => {
      vi.mocked(api.getFeed).mockResolvedValue({
        entries: [makeFeedEntry()],
        hasMore: false,
      })

      const wrapper = await mountView()

      expect(wrapper.find('.feed-more').exists()).toBe(false)

      wrapper.unmount()
    })

    it('shows a friendly empty state when nothing has happened yet', async () => {
      vi.mocked(api.getFeed).mockResolvedValue({ entries: [], hasMore: false })

      const wrapper = await mountView()

      expect(wrapper.find('.feed-empty').text()).toBe(
        'Nothing has happened yet — make the first tag!',
      )
      expect(wrapper.findAll('.feed-item')).toHaveLength(0)

      wrapper.unmount()
    })

    it('shows the load error when the first page fails', async () => {
      vi.mocked(api.getFeed).mockRejectedValue(new Error('Network down'))

      const wrapper = await mountView()

      expect(wrapper.find('.feed-status').text()).toBe("Couldn't load the activity. Try again.")
      expect(wrapper.find('.feed-empty').exists()).toBe(false)

      wrapper.unmount()
    })

    it('hides the section when the game could not be loaded', async () => {
      // The API answers with null for a game that does not exist.
      vi.mocked(api.getGame).mockResolvedValue(null as unknown as GameDto)

      const wrapper = await mountView()

      expect(wrapper.find('.feed').exists()).toBe(false)
      expect(wrapper.find('.empty').exists()).toBe(true)

      wrapper.unmount()
    })
  })
})
