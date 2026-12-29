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
    comebackThresholdTags: 2,
    comebackBonusPoints: 50,
    comebackWindowHours: 12,
    revengeBonusPoints: 50,
    grudgeOfferExpiryHours: 24,
    finalStretchHours: 2,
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

async function mountView(locale: 'en' | 'nl' = 'en') {
  const i18nOptions = withI18n(locale)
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
    it('sits near the top of the page content, after the alert banners', async () => {
      const wrapper = await mountView()
      const header = wrapper.find('.game-header').element
      const feed = wrapper.find('.feed').element
      const hero = wrapper.find('.hero-section').element

      expect(header.compareDocumentPosition(feed) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy()
      // The alert banners render conditionally; whichever are present must come before the feed.
      for (const banner of ['.left-banner', '.safe-time-banner']) {
        const element = wrapper.find(banner)
        if (element.exists()) {
          expect(
            element.element.compareDocumentPosition(feed) & Node.DOCUMENT_POSITION_FOLLOWING,
          ).toBeTruthy()
        }
      }
      expect(feed.compareDocumentPosition(hero) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy()

      wrapper.unmount()
    })

    it('renders rows newest first, story and dash-separated time on one line', async () => {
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

      expect(wrapper.find('.feed-title').text()).toBe('Recent activity')
      const rows = wrapper.findAll('.feed-window .feed-row')
      expect(rows.map((row) => row.find('.feed-line').text())).toEqual([
        'Ana took the lead from Tom — just now',
        'Denied! Someone tried to tag Tom — just now',
        'Ana tagged Tom — just now',
      ])
      expect(rows[0].classes()).toContain('feed-row--lead')
      expect(rows[1].classes()).toContain('feed-row--denied')
      expect(rows[2].classes()).toContain('feed-row--confirmed')

      wrapper.unmount()
    })

    it('renders badge rows with the award icon and highlight', async () => {
      vi.mocked(api.getFeed).mockResolvedValue({
        entries: [
          makeFeedEntry({
            id: 'entry-badge',
            type: FeedEventType.BadgeAwarded,
            text: 'Alice earned First Blood',
          }),
        ],
        hasMore: false,
      })

      const wrapper = await mountView()
      const row = wrapper.find('.feed-window .feed-row')

      expect(row.classes()).toContain('feed-row--badge')
      expect(row.find('.feed-icon svg').classes()).toContain('lucide-award')
      expect(row.find('.feed-line').text()).toContain('Alice earned First Blood')

      wrapper.unmount()
    })

    it('shows a compact relative timestamp per row', async () => {
      vi.mocked(api.getFeed).mockResolvedValue({
        entries: [
          makeFeedEntry({ id: 'entry-2', createdAt: minutesAgo(5) }),
          makeFeedEntry({ id: 'entry-1', createdAt: minutesAgo(3 * 60 + 1) }),
        ],
        hasMore: false,
      })

      const wrapper = await mountView()
      const times = wrapper.findAll('.feed-time')

      expect(times[0].text()).toBe('— 5m')
      expect(times[1].text()).toBe('— 3h')

      wrapper.unmount()
    })

    it('expands the window to a full-screen view and collapses it again', async () => {
      vi.mocked(api.getFeed).mockResolvedValue({
        entries: [makeFeedEntry()],
        hasMore: false,
      })

      const wrapper = await mountView()
      const toggle = wrapper.find('.feed-toggle')

      expect(wrapper.find('.feed').classes()).not.toContain('feed--expanded')
      expect(toggle.attributes('aria-label')).toBe('Expand activity')

      await toggle.trigger('click')

      expect(wrapper.find('.feed').classes()).toContain('feed--expanded')
      expect(wrapper.find('.feed').attributes('role')).toBe('dialog')
      expect(wrapper.find('.feed-toggle').attributes('aria-label')).toBe('Collapse activity')
      // The same list is shown in both states, so entries survive the toggle.
      expect(wrapper.findAll('.feed-row')).toHaveLength(1)

      await wrapper.find('.feed-toggle').trigger('click')

      expect(wrapper.find('.feed').classes()).not.toContain('feed--expanded')
      expect(wrapper.find('.feed').attributes('role')).toBeUndefined()

      wrapper.unmount()
    })

    it('collapses the expanded view on Escape', async () => {
      const wrapper = await mountView()
      await wrapper.find('.feed-toggle').trigger('click')
      expect(wrapper.find('.feed').classes()).toContain('feed--expanded')

      window.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape' }))
      await flushPromises()

      expect(wrapper.find('.feed').classes()).not.toContain('feed--expanded')

      wrapper.unmount()
    })

    it('shows Load more inside the window and loads the next page', async () => {
      vi.mocked(api.getFeed).mockResolvedValue({
        entries: [makeFeedEntry({ id: 'entry-2' }), makeFeedEntry({ id: 'entry-1' })],
        hasMore: true,
      })

      const wrapper = await mountView()
      const loadMoreButton = wrapper.find('.feed-window .feed-more')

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

    it('renders the Dutch story in Dutch locale when textNl is present', async () => {
      vi.mocked(api.getFeed).mockResolvedValue({
        entries: [
          makeFeedEntry({
            id: 'entry-1',
            text: 'Ana tagged Tom',
            textNl: 'Ana heeft Tom getagd',
          }),
        ],
        hasMore: false,
      })

      const wrapper = await mountView('nl')

      expect(wrapper.find('.feed-window .feed-row .feed-line').text()).toContain(
        'Ana heeft Tom getagd',
      )
      expect(wrapper.find('.feed-window .feed-row .feed-line').text()).not.toContain(
        'Ana tagged Tom',
      )

      wrapper.unmount()
    })

    it('falls back to the English story in Dutch locale when textNl is null', async () => {
      vi.mocked(api.getFeed).mockResolvedValue({
        entries: [
          makeFeedEntry({
            id: 'entry-1',
            text: 'Ana tagged Tom',
            textNl: null,
          }),
        ],
        hasMore: false,
      })

      const wrapper = await mountView('nl')

      expect(wrapper.find('.feed-window .feed-row .feed-line').text()).toContain('Ana tagged Tom')

      wrapper.unmount()
    })

    it('renders the English story in English locale even when textNl is present', async () => {
      vi.mocked(api.getFeed).mockResolvedValue({
        entries: [
          makeFeedEntry({
            id: 'entry-1',
            text: 'Ana tagged Tom',
            textNl: 'Ana heeft Tom getagd',
          }),
        ],
        hasMore: false,
      })

      const wrapper = await mountView('en')

      expect(wrapper.find('.feed-window .feed-row .feed-line').text()).toContain('Ana tagged Tom')
      expect(wrapper.find('.feed-window .feed-row .feed-line').text()).not.toContain(
        'Ana heeft Tom getagd',
      )

      wrapper.unmount()
    })

    it('shows a friendly empty state when nothing has happened yet', async () => {
      vi.mocked(api.getFeed).mockResolvedValue({ entries: [], hasMore: false })

      const wrapper = await mountView()

      expect(wrapper.find('.feed-empty').text()).toBe(
        'Nothing has happened yet — make the first tag!',
      )
      expect(wrapper.findAll('.feed-row')).toHaveLength(0)

      wrapper.unmount()
    })

    it('shows the load error when the first page fails', async () => {
      vi.mocked(api.getFeed).mockRejectedValue(new Error('Network down'))

      const wrapper = await mountView()

      expect(wrapper.find('.feed-placeholder').text()).toBe(
        "Couldn't load the activity. Try again.",
      )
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
