import { GameStatus } from '@/types'

/** Number of milliseconds a finished game stays visible before it auto-archives. */
export const ARCHIVE_AFTER_MS = 7 * 24 * 60 * 60 * 1000

/** Minimal shape needed to decide whether a game belongs in the archived section. */
export interface ArchivableGame {
  status: GameStatus
  endedAt?: string
  isHidden?: boolean
}

/**
 * A game belongs in the archived section when it is a finished game that was
 * either manually hidden or ended more than seven days ago.
 */
export function isGameArchived(game: ArchivableGame, now: Date = new Date()): boolean {
  if (game.status !== GameStatus.Ended) return false
  if (game.isHidden) return true
  if (!game.endedAt) return false

  const endedMs = new Date(game.endedAt).getTime()
  if (Number.isNaN(endedMs)) return false

  return now.getTime() - endedMs > ARCHIVE_AFTER_MS
}
