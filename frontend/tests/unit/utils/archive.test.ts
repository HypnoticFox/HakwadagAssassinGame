import { describe, it, expect } from 'vitest'

import { GameStatus } from '@/types'
import { ARCHIVE_AFTER_MS, isGameArchived } from '@/utils/archive'

const now = new Date('2026-01-20T12:00:00Z')

function endedAgo(ms: number): string {
  return new Date(now.getTime() - ms).toISOString()
}

describe('isGameArchived', () => {
  it('returns false for games that are not ended', () => {
    expect(isGameArchived({ status: GameStatus.Active }, now)).toBe(false)
    expect(isGameArchived({ status: GameStatus.NotStarted }, now)).toBe(false)
  })

  it('returns true for a manually hidden ended game', () => {
    expect(
      isGameArchived({ status: GameStatus.Ended, isHidden: true, endedAt: endedAgo(0) }, now),
    ).toBe(true)
  })

  it('returns false for an ended game within seven days', () => {
    expect(
      isGameArchived({ status: GameStatus.Ended, endedAt: endedAgo(6 * 24 * 60 * 60 * 1000) }, now),
    ).toBe(false)
  })

  it('returns false for an ended game exactly seven days old', () => {
    expect(
      isGameArchived({ status: GameStatus.Ended, endedAt: endedAgo(ARCHIVE_AFTER_MS) }, now),
    ).toBe(false)
  })

  it('returns true for an ended game older than seven days', () => {
    expect(
      isGameArchived({ status: GameStatus.Ended, endedAt: endedAgo(ARCHIVE_AFTER_MS + 1) }, now),
    ).toBe(true)
  })

  it('returns false when endedAt is missing or invalid', () => {
    expect(isGameArchived({ status: GameStatus.Ended }, now)).toBe(false)
    expect(isGameArchived({ status: GameStatus.Ended, endedAt: 'not-a-date' }, now)).toBe(false)
  })
})
