import type { Component } from 'vue'
import { Droplet, Flame, Hourglass, Skull, Swords, Trophy } from '@lucide/vue'

import { BadgeType } from '@/types'

/**
 * Semantic tone per badge. Each tone maps to a pair of design tokens in the
 * component that renders it: the vivid token for the icon and the matching
 * `-text` token for the small label, so the label stays readable on
 * `--surface` in both themes.
 */
export type BadgeTone = 'danger' | 'primary' | 'warning' | 'success'

export interface BadgeDisplay {
  icon: Component
  labelKey: string
  tone: BadgeTone
}

export const BADGE_DISPLAY: Record<BadgeType, BadgeDisplay> = {
  [BadgeType.FirstBlood]: { icon: Droplet, labelKey: 'badges.firstBlood', tone: 'danger' },
  [BadgeType.Revenge]: { icon: Swords, labelKey: 'badges.revenge', tone: 'primary' },
  [BadgeType.Feud]: { icon: Flame, labelKey: 'badges.feud', tone: 'primary' },
  [BadgeType.Vendetta]: { icon: Skull, labelKey: 'badges.vendetta', tone: 'primary' },
  [BadgeType.FinalHour]: { icon: Hourglass, labelKey: 'badges.finalHour', tone: 'warning' },
  [BadgeType.HatTrick]: { icon: Trophy, labelKey: 'badges.hatTrick', tone: 'success' },
}
