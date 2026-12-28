import type { Component } from 'vue'
import { Droplet, Flame, Hourglass, Skull, Swords, Trophy } from '@lucide/vue'

import { BadgeType } from '@/types'

export type BadgeTone = 'primary' | 'muted'

export interface BadgeDisplay {
  icon: Component
  labelKey: string
  tone: BadgeTone
}

export const BADGE_DISPLAY: Record<BadgeType, BadgeDisplay> = {
  [BadgeType.FirstBlood]: { icon: Droplet, labelKey: 'badges.firstBlood', tone: 'muted' },
  [BadgeType.Revenge]: { icon: Swords, labelKey: 'badges.revenge', tone: 'primary' },
  [BadgeType.Feud]: { icon: Flame, labelKey: 'badges.feud', tone: 'primary' },
  [BadgeType.Vendetta]: { icon: Skull, labelKey: 'badges.vendetta', tone: 'primary' },
  [BadgeType.FinalHour]: { icon: Hourglass, labelKey: 'badges.finalHour', tone: 'muted' },
  [BadgeType.HatTrick]: { icon: Trophy, labelKey: 'badges.hatTrick', tone: 'muted' },
}
