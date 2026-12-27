import { describe, it, expect, beforeEach, vi } from 'vitest'
import { setActivePinia, createPinia } from 'pinia'
import { useFeedStore } from '@/stores/feed'
import { api } from '@/api/client'
import { FeedEventType, type FeedEntryDto, type FeedPageDto } from '@/types'

vi.mock('@/api/client', () => ({
  api: {
    getFeed: vi.fn(),
  },
}))

function makeEntry(overrides: Partial<FeedEntryDto> = {}): FeedEntryDto {
  return {
    id: 'entry-1',
    type: FeedEventType.TagConfirmed,
    text: 'Alice tagged Bob',
    createdAt: '2024-01-01T00:00:00Z',
    actorPlayerId: 'p1',
    targetPlayerId: 'p2',
    ...overrides,
  }
}

beforeEach(() => {
  setActivePinia(createPinia())
  vi.clearAllMocks()
})

describe('feed store', () => {
  describe('initial state', () => {
    it('has default values', () => {
      const store = useFeedStore()
      expect(store.entries).toEqual([])
      expect(store.hasMore).toBe(false)
      expect(store.isLoading).toBe(false)
      expect(store.error).toBeNull()
    })
  })

  describe('loadFeed', () => {
    it('replaces entries and hasMore with the first page', async () => {
      const entries = [
        makeEntry({ id: 'entry-3' }),
        makeEntry({ id: 'entry-2', type: FeedEventType.LeadChange }),
      ]
      const page: FeedPageDto = { entries, hasMore: true }
      vi.mocked(api.getFeed).mockResolvedValue(page)
      const store = useFeedStore()
      store.entries = [makeEntry({ id: 'stale-entry' })]

      const result = await store.loadFeed('g1')

      expect(api.getFeed).toHaveBeenCalledWith('g1')
      expect(result).toBe(page)
      expect(store.entries).toEqual(entries)
      expect(store.hasMore).toBe(true)
      expect(store.isLoading).toBe(false)
    })

    it('sets hasMore false when the API reports no more pages', async () => {
      vi.mocked(api.getFeed).mockResolvedValue({ entries: [], hasMore: false })
      const store = useFeedStore()

      await store.loadFeed('g1')

      expect(store.entries).toEqual([])
      expect(store.hasMore).toBe(false)
    })

    it('sets error and rethrows on failure', async () => {
      vi.mocked(api.getFeed).mockRejectedValue(new Error('Forbidden'))
      const store = useFeedStore()

      await expect(store.loadFeed('g1')).rejects.toThrow('Forbidden')
      expect(store.error).toBe('Forbidden')
      expect(store.isLoading).toBe(false)
    })

    it('manages loading state', async () => {
      vi.mocked(api.getFeed).mockResolvedValue({ entries: [], hasMore: false })
      const store = useFeedStore()

      const promise = store.loadFeed('g1')
      expect(store.isLoading).toBe(true)
      await promise
      expect(store.isLoading).toBe(false)
    })
  })

  describe('loadMore', () => {
    it('appends the next page using the oldest entry id as cursor and dedupes', async () => {
      const store = useFeedStore()
      const newest = makeEntry({ id: 'entry-4' })
      const older = makeEntry({ id: 'entry-3' })
      store.entries = [newest, older]
      store.hasMore = true

      const page: FeedPageDto = {
        entries: [
          makeEntry({ id: 'entry-2', type: FeedEventType.TagDenied }),
          older,
          makeEntry({ id: 'entry-1', type: FeedEventType.LeadChange }),
        ],
        hasMore: false,
      }
      vi.mocked(api.getFeed).mockResolvedValue(page)

      const result = await store.loadMore('g1')

      expect(api.getFeed).toHaveBeenCalledWith('g1', 'entry-3')
      expect(result).toBe(page)
      expect(store.entries.map((entry) => entry.id)).toEqual([
        'entry-4',
        'entry-3',
        'entry-2',
        'entry-1',
      ])
      expect(store.hasMore).toBe(false)
      expect(store.isLoading).toBe(false)
    })

    it('does nothing when hasMore is false', async () => {
      const store = useFeedStore()
      store.entries = [makeEntry({ id: 'entry-1' })]
      store.hasMore = false

      const result = await store.loadMore('g1')

      expect(result).toBeNull()
      expect(api.getFeed).not.toHaveBeenCalled()
      expect(store.entries.map((entry) => entry.id)).toEqual(['entry-1'])
    })

    it('does nothing while a load is already in flight', async () => {
      const store = useFeedStore()
      store.hasMore = true
      store.isLoading = true

      const result = await store.loadMore('g1')

      expect(result).toBeNull()
      expect(api.getFeed).not.toHaveBeenCalled()
    })

    it('sets error and rethrows on failure', async () => {
      const store = useFeedStore()
      store.entries = [makeEntry({ id: 'entry-2' })]
      store.hasMore = true
      vi.mocked(api.getFeed).mockRejectedValue(new Error('Network down'))

      await expect(store.loadMore('g1')).rejects.toThrow('Network down')
      expect(store.error).toBe('Network down')
      expect(store.isLoading).toBe(false)
      expect(store.entries.map((entry) => entry.id)).toEqual(['entry-2'])
    })
  })

  describe('prependEntry', () => {
    it('inserts a new entry at the top', () => {
      const store = useFeedStore()
      store.entries = [makeEntry({ id: 'entry-1' })]

      store.prependEntry(makeEntry({ id: 'entry-2' }))

      expect(store.entries.map((entry) => entry.id)).toEqual(['entry-2', 'entry-1'])
    })

    it('ignores an entry whose id is already present', () => {
      const store = useFeedStore()
      store.entries = [makeEntry({ id: 'entry-2' }), makeEntry({ id: 'entry-1' })]

      store.prependEntry(makeEntry({ id: 'entry-1' }))

      expect(store.entries.map((entry) => entry.id)).toEqual(['entry-2', 'entry-1'])
    })

    it('inserts into an empty list', () => {
      const store = useFeedStore()
      const entry = makeEntry({ id: 'entry-1' })

      store.prependEntry(entry)

      expect(store.entries).toEqual([entry])
    })
  })

  describe('clear', () => {
    it('resets all state', () => {
      const store = useFeedStore()
      store.entries = [makeEntry({ id: 'entry-1' })]
      store.hasMore = true
      store.isLoading = true
      store.error = 'boom'

      store.clear()

      expect(store.entries).toEqual([])
      expect(store.hasMore).toBe(false)
      expect(store.isLoading).toBe(false)
      expect(store.error).toBeNull()
    })
  })
})
