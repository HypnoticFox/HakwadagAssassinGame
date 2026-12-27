import { defineStore } from 'pinia'
import { ref } from 'vue'

import { api } from '@/api/client'
import type { FeedEntryDto, FeedPageDto } from '@/types'

export const useFeedStore = defineStore('feed', () => {
  const entries = ref<FeedEntryDto[]>([])
  const hasMore = ref(false)
  const isLoading = ref(false)
  const error = ref<string | null>(null)

  async function loadFeed(gameId: string) {
    isLoading.value = true
    error.value = null
    try {
      const page = await api.getFeed(gameId)
      entries.value = page.entries
      hasMore.value = page.hasMore
      return page
    } catch (err) {
      if (err instanceof Error) {
        error.value = err.message
      }
      throw err
    } finally {
      isLoading.value = false
    }
  }

  async function loadMore(gameId: string): Promise<FeedPageDto | null> {
    if (isLoading.value || !hasMore.value) {
      return null
    }
    isLoading.value = true
    error.value = null
    try {
      const oldest = entries.value[entries.value.length - 1]
      const page = await api.getFeed(gameId, oldest?.id)
      const existingIds = new Set(entries.value.map((entry) => entry.id))
      const freshEntries = page.entries.filter((entry) => !existingIds.has(entry.id))
      entries.value = [...entries.value, ...freshEntries]
      hasMore.value = page.hasMore
      return page
    } catch (err) {
      if (err instanceof Error) {
        error.value = err.message
      }
      throw err
    } finally {
      isLoading.value = false
    }
  }

  function prependEntry(entry: FeedEntryDto) {
    if (entries.value.some((existing) => existing.id === entry.id)) {
      return
    }
    entries.value = [entry, ...entries.value]
  }

  function clear() {
    entries.value = []
    hasMore.value = false
    isLoading.value = false
    error.value = null
  }

  return {
    entries,
    hasMore,
    isLoading,
    error,
    loadFeed,
    loadMore,
    prependEntry,
    clear,
  }
})
