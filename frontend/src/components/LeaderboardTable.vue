<script setup lang="ts">
import { computed } from 'vue'
import { useI18n } from 'vue-i18n'
import type { BadgeCountDto, LeaderboardEntryDto } from '@/types'
import { BADGE_DISPLAY } from '@/utils/badges'

const { t } = useI18n()

const props = defineProps<{
  entries: LeaderboardEntryDto[]
}>()

interface RankedEntry extends LeaderboardEntryDto {
  rank: number
}

// A repeat badge appends a " ×N" counter to its localized label.
function badgeLabel(badge: BadgeCountDto): string {
  const label = t(BADGE_DISPLAY[badge.type].labelKey)
  return badge.count >= 2 ? `${label} ×${badge.count}` : label
}

// Competition ranking: tied scores share a rank and the next rank skips ahead (1, 2, 2, 4).
// The backend already sorts entries by score descending, so equal scores are contiguous.
const rankedEntries = computed<RankedEntry[]>(() => {
  const result: RankedEntry[] = []
  for (let i = 0; i < props.entries.length; i++) {
    const entry = props.entries[i]
    const rank = i > 0 && props.entries[i - 1].score === entry.score ? result[i - 1].rank : i + 1
    result.push({ ...entry, rank })
  }
  return result
})
</script>

<template>
  <div class="leaderboard-table-wrapper">
    <table class="leaderboard-table">
      <thead>
        <tr>
          <th scope="col">
            {{ $t('leaderboard.table.rank') }}
          </th>
          <th scope="col">
            {{ $t('leaderboard.table.player') }}
          </th>
          <th scope="col" class="numeric">
            {{ $t('leaderboard.table.tags') }}
          </th>
          <th scope="col" class="numeric">
            {{ $t('leaderboard.table.score') }}
          </th>
        </tr>
      </thead>
      <tbody>
        <tr
          v-for="entry in rankedEntries"
          :key="entry.player.id"
          :class="{ 'leader-row': entry.rank === 1 }"
        >
          <td class="rank">
            <span class="rank-badge">{{ entry.rank }}</span>
          </td>
          <td class="player-cell">
            <div class="player-avatar">
              <img
                v-if="entry.player.avatarUrl"
                :src="entry.player.avatarUrl"
                :alt="entry.player.displayName"
              />
              <span v-else>{{ entry.player.displayName.charAt(0).toUpperCase() }}</span>
            </div>
            <div class="player-meta">
              <span class="player-name">{{ entry.player.displayName }}</span>
              <span v-if="entry.badges.length > 0" class="player-badges">
                <template v-for="badge in entry.badges" :key="badge.type">
                  <span
                    v-if="BADGE_DISPLAY[badge.type]"
                    class="badge"
                    :class="`badge--${BADGE_DISPLAY[badge.type].tone}`"
                    :title="$t(BADGE_DISPLAY[badge.type].labelKey)"
                  >
                    <component
                      :is="BADGE_DISPLAY[badge.type].icon"
                      :size="14"
                      class="badge-icon"
                      aria-hidden="true"
                    />
                    <span class="badge-label">{{ badgeLabel(badge) }}</span>
                  </span>
                </template>
              </span>
            </div>
          </td>
          <td class="numeric">
            {{ entry.tags }}
          </td>
          <td class="numeric score">
            {{ entry.score }}
          </td>
        </tr>
      </tbody>
    </table>
  </div>
</template>

<style scoped>
.leaderboard-table-wrapper {
  background: var(--surface);
  border: 1px solid var(--border);
  border-radius: 1rem;
  overflow: hidden;
}

.leaderboard-table {
  border-collapse: collapse;
  width: 100%;
}

.leaderboard-table th,
.leaderboard-table td {
  padding: 0.875rem 1rem;
  text-align: left;
}

.leaderboard-table th {
  background: var(--background);
  color: var(--text-muted);
  font-size: 0.75rem;
  font-weight: 700;
  text-transform: uppercase;
}

.leaderboard-table td {
  border-top: 1px solid var(--border);
}

.leader-row {
  background: var(--primary-light);
}

.numeric {
  text-align: right;
}

.rank {
  width: 3rem;
}

.rank-badge {
  align-items: center;
  background: var(--border);
  border-radius: 50%;
  color: var(--text-muted);
  display: inline-flex;
  font-size: 0.75rem;
  font-weight: 700;
  height: 1.75rem;
  justify-content: center;
  width: 1.75rem;
}

.leader-row .rank-badge {
  background: var(--primary);
  color: var(--text-inverse);
}

.player-cell {
  align-items: center;
  display: flex;
  gap: 0.75rem;
}

.player-avatar {
  align-items: center;
  background: var(--primary);
  border-radius: 50%;
  color: var(--text-inverse);
  display: flex;
  flex-shrink: 0;
  font-size: 0.75rem;
  font-weight: 700;
  height: 2rem;
  justify-content: center;
  overflow: hidden;
  width: 2rem;
}

.player-avatar img {
  height: 100%;
  object-fit: cover;
  width: 100%;
}

.player-name {
  font-weight: 600;
}

/*
 * Name and badges share one wrapping row, so a long badge list drops to a
 * second line instead of squeezing the name on narrow screens.
 */
.player-meta {
  align-items: center;
  display: flex;
  flex-wrap: wrap;
  gap: 0.125rem 0.5rem;
  min-width: 0;
}

.player-badges {
  align-items: center;
  display: flex;
  flex-wrap: wrap;
  gap: 0.125rem 0.625rem;
}

.badge {
  align-items: center;
  display: inline-flex;
  flex-shrink: 0;
  gap: 0.25rem;
  /* Tone defaults; the modifiers below override them. */
  --badge-icon: var(--text-muted);
  --badge-label: var(--text-muted);
}

.badge-icon {
  color: var(--badge-icon);
  flex-shrink: 0;
}

/*
 * The icon alone left players guessing, so every badge states itself. Kept
 * small and letterspaced so a row with several badges stays quiet, and the
 * label never breaks mid-word.
 */
.badge-label {
  color: var(--badge-label);
  font-size: 0.6875rem;
  font-weight: 700;
  letter-spacing: 0.06em;
  line-height: 1;
  text-transform: uppercase;
  white-space: nowrap;
}

/*
 * Icons take the vivid token for instant colour recognition; labels take the
 * matching readable token because 11px text needs more contrast than a glyph
 * does. `--primary-hover` is the readable shade of the primary tone in both
 * themes (there is no `--primary-text`).
 */
.badge--danger {
  --badge-icon: var(--danger);
  --badge-label: var(--danger-text);
}

.badge--primary {
  --badge-icon: var(--primary);
  --badge-label: var(--primary-hover);
}

.badge--warning {
  --badge-icon: var(--warning);
  --badge-label: var(--warning-text);
}

.badge--success {
  --badge-icon: var(--success);
  --badge-label: var(--success-text);
}

.score {
  color: var(--primary);
  font-weight: 700;
}

/*
 * Badge labels never break mid-word, so they widen the player column. On a
 * narrow phone that pushed the score column out of the clipped wrapper, so the
 * cells trade horizontal padding for it and all four columns stay on screen.
 */
@media (max-width: 480px) {
  .leaderboard-table th,
  .leaderboard-table td {
    padding: 0.875rem 0.5rem;
  }
}

/* The smallest phones need the fixed chrome trimmed as well to fit a label. */
@media (max-width: 360px) {
  .leaderboard-table th {
    font-size: 0.6875rem;
  }

  .rank {
    width: 2.25rem;
  }

  .player-cell {
    gap: 0.5rem;
  }

  /* Matches the rank badge, so the two circles keep their size relation. */
  .player-avatar {
    height: 1.75rem;
    width: 1.75rem;
  }
}
</style>
