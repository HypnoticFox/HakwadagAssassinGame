import { describe, it, expect } from 'vitest'
import { mount } from '@vue/test-utils'
import LeaderboardTable from '@/components/LeaderboardTable.vue'
import { BadgeType, type BadgeCountDto, type LeaderboardEntryDto } from '@/types'
import { withI18n } from '../helpers/i18n'

function makeEntry(overrides: Partial<LeaderboardEntryDto> = {}): LeaderboardEntryDto {
  return {
    player: { id: 'p1', email: 'a@b.c', displayName: 'Alice', avatarUrl: undefined },
    score: 100,
    tags: 2,
    badges: [],
    ...overrides,
  }
}

describe('LeaderboardTable.vue', () => {
  it('renders table headers', () => {
    const wrapper = mount(LeaderboardTable, {
      props: { entries: [] },
      ...withI18n(),
    })
    const headers = wrapper.findAll('th')
    expect(headers).toHaveLength(4)
    expect(headers[0].text()).toBe('Rank')
    expect(headers[1].text()).toBe('Player')
    expect(headers[2].text()).toBe('Tags')
    expect(headers[3].text()).toBe('Score')
  })

  it('renders player entries with correct rank', () => {
    const entries = [
      makeEntry({
        player: { id: 'p1', displayName: 'Alice', email: 'a@b.c' },
        score: 100,
        tags: 5,
      }),
      makeEntry({ player: { id: 'p2', displayName: 'Bob', email: 'b@c.d' }, score: 50, tags: 3 }),
    ]
    const wrapper = mount(LeaderboardTable, {
      props: { entries },
      ...withI18n(),
    })
    const rows = wrapper.findAll('tbody tr')
    expect(rows).toHaveLength(2)
    expect(rows[0].text()).toContain('1')
    expect(rows[0].text()).toContain('Alice')
    expect(rows[0].text()).toContain('5')
    expect(rows[0].text()).toContain('100')
    expect(rows[1].text()).toContain('2')
    expect(rows[1].text()).toContain('Bob')
    expect(rows[1].text()).toContain('3')
    expect(rows[1].text()).toContain('50')
  })

  it('assigns the same rank to players with the same score (competition ranking)', () => {
    const entries = [
      makeEntry({
        player: { id: 'p1', displayName: 'Alice', email: 'a@b.c' },
        score: 100,
        tags: 5,
      }),
      makeEntry({ player: { id: 'p2', displayName: 'Bob', email: 'b@c.d' }, score: 50, tags: 3 }),
      makeEntry({ player: { id: 'p3', displayName: 'Carol', email: 'c@d.e' }, score: 50, tags: 2 }),
      makeEntry({ player: { id: 'p4', displayName: 'Dave', email: 'd@e.f' }, score: 25, tags: 1 }),
    ]
    const wrapper = mount(LeaderboardTable, {
      props: { entries },
      ...withI18n(),
    })
    const ranks = wrapper.findAll('tbody tr .rank-badge').map((badge) => badge.text())
    expect(ranks).toEqual(['1', '2', '2', '4'])
  })

  it('displays player avatar initial when no avatarUrl', () => {
    const entries = [makeEntry({ player: { id: 'p1', displayName: 'Charlie', email: 'c@d.e' } })]
    const wrapper = mount(LeaderboardTable, {
      props: { entries },
      ...withI18n(),
    })
    // The avatar should show the first letter of the display name
    expect(wrapper.find('.player-avatar span').exists()).toBe(true)
    expect(wrapper.find('.player-avatar span').text()).toBe('C')
  })

  it('renders img when avatarUrl is present', () => {
    const entries = [
      makeEntry({
        player: {
          id: 'p1',
          displayName: 'Dave',
          email: 'd@e.f',
          avatarUrl: 'https://example.com/avatar.png',
        },
      }),
    ]
    const wrapper = mount(LeaderboardTable, {
      props: { entries },
      ...withI18n(),
    })
    const img = wrapper.find('.player-avatar img')
    expect(img.exists()).toBe(true)
    expect(img.attributes('src')).toBe('https://example.com/avatar.png')
    expect(img.attributes('alt')).toBe('Dave')
  })

  describe('first place styling', () => {
    it('adds leader-row class to first place row', () => {
      const entries = [
        makeEntry({
          player: { id: 'p1', displayName: 'Alice', email: 'a@b.c' },
          score: 100,
          tags: 5,
        }),
        makeEntry({ player: { id: 'p2', displayName: 'Bob', email: 'b@c.d' }, score: 50, tags: 3 }),
      ]
      const wrapper = mount(LeaderboardTable, {
        props: { entries },
        ...withI18n(),
      })
      const rows = wrapper.findAll('tbody tr')
      expect(rows[0].classes()).toContain('leader-row')
      expect(rows[1].classes()).not.toContain('leader-row')
    })

    it('does not add leader-row when entries is empty', () => {
      const wrapper = mount(LeaderboardTable, {
        props: { entries: [] },
        ...withI18n(),
      })
      expect(wrapper.find('tbody').exists()).toBe(true)
    })

    it('only first row has leader-row class', () => {
      const entry = makeEntry({ player: { id: 'p1', displayName: 'Alice', email: 'a@b.c' } })
      const wrapper = mount(LeaderboardTable, {
        props: { entries: [entry] },
        ...withI18n(),
      })
      const row = wrapper.find('tbody tr')
      expect(row.classes()).toContain('leader-row')
    })

    it('highlights all rank-1 rows when scores tie for first', () => {
      const entries = [
        makeEntry({
          player: { id: 'p1', displayName: 'Alice', email: 'a@b.c' },
          score: 100,
          tags: 5,
        }),
        makeEntry({
          player: { id: 'p2', displayName: 'Bob', email: 'b@c.d' },
          score: 100,
          tags: 3,
        }),
        makeEntry({
          player: { id: 'p3', displayName: 'Carol', email: 'c@d.e' },
          score: 50,
          tags: 2,
        }),
      ]
      const wrapper = mount(LeaderboardTable, {
        props: { entries },
        ...withI18n(),
      })
      const rows = wrapper.findAll('tbody tr')
      expect(rows[0].classes()).toContain('leader-row')
      expect(rows[1].classes()).toContain('leader-row')
      expect(rows[2].classes()).not.toContain('leader-row')
    })
  })

  describe('badges', () => {
    const allBadges: BadgeCountDto[] = [
      { type: BadgeType.FirstBlood, count: 1 },
      { type: BadgeType.Revenge, count: 1 },
      { type: BadgeType.Feud, count: 1 },
      { type: BadgeType.Vendetta, count: 1 },
      { type: BadgeType.FinalHour, count: 1 },
      { type: BadgeType.HatTrick, count: 1 },
    ]

    function mountWithBadges(badges: BadgeCountDto[]) {
      return mount(LeaderboardTable, {
        props: { entries: [makeEntry({ badges })] },
        ...withI18n(),
      })
    }

    it('renders an icon with a title for every badge', () => {
      const wrapper = mountWithBadges(allBadges)

      const badges = wrapper.findAll('.player-badges .badge')
      expect(badges).toHaveLength(6)
      expect(badges.map((badge) => badge.attributes('title'))).toEqual([
        'First Blood',
        'Revenge',
        'Feud',
        'Vendetta',
        'Final Hour',
        'Hat-trick',
      ])
      expect(badges.map((badge) => badge.find('svg').classes())).toEqual([
        expect.arrayContaining(['lucide-droplet']),
        expect.arrayContaining(['lucide-swords']),
        expect.arrayContaining(['lucide-flame']),
        expect.arrayContaining(['lucide-skull']),
        expect.arrayContaining(['lucide-hourglass']),
        expect.arrayContaining(['lucide-trophy']),
      ])
    })

    it('renders a readable label next to every badge icon', () => {
      const wrapper = mountWithBadges(allBadges)

      const labels = wrapper.findAll('.player-badges .badge .badge-label')
      expect(labels.map((label) => label.text())).toEqual([
        'First Blood',
        'Revenge',
        'Feud',
        'Vendetta',
        'Final Hour',
        'Hat-trick',
      ])
    })

    it('renders every badge label in the active locale', () => {
      const wrapper = mount(LeaderboardTable, {
        props: { entries: [makeEntry({ badges: [{ type: BadgeType.FirstBlood, count: 1 }] })] },
        ...withI18n('nl'),
      })

      expect(wrapper.find('.badge-label').text()).toBe('Eerste bloed')
    })

    it('appends a repeat counter when a badge is earned two or more times', () => {
      const wrapper = mountWithBadges([{ type: BadgeType.Revenge, count: 3 }])

      expect(wrapper.find('.badge-label').text()).toBe('Revenge ×3')
    })

    it('renders no counter when a badge is earned exactly once', () => {
      const wrapper = mountWithBadges([{ type: BadgeType.Revenge, count: 1 }])

      expect(wrapper.find('.badge-label').text()).toBe('Revenge')
    })

    it('gives every badge its semantic tone class', () => {
      const wrapper = mountWithBadges(allBadges)

      const tones = wrapper
        .findAll('.player-badges .badge')
        .map((badge) => badge.classes().filter((name) => name.startsWith('badge--')))
      expect(tones).toEqual([
        ['badge--danger'],
        ['badge--primary'],
        ['badge--primary'],
        ['badge--primary'],
        ['badge--warning'],
        ['badge--success'],
      ])
    })

    it('renders no badges when the player has none', () => {
      const wrapper = mount(LeaderboardTable, {
        props: { entries: [makeEntry({ badges: [] })] },
        ...withI18n(),
      })

      expect(wrapper.find('.player-badges').exists()).toBe(false)
    })
  })

  it('renders empty table body when no entries', () => {
    const wrapper = mount(LeaderboardTable, {
      props: { entries: [] },
      ...withI18n(),
    })
    expect(wrapper.findAll('tbody tr')).toHaveLength(0)
  })
})
