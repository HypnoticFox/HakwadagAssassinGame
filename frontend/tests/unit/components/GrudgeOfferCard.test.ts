import { describe, it, expect, beforeEach, afterEach, vi } from 'vitest'
import { mount } from '@vue/test-utils'

import GrudgeOfferCard from '@/components/GrudgeOfferCard.vue'
import { withI18n } from '../helpers/i18n'

function mountCard(props: Partial<InstanceType<typeof GrudgeOfferCard>['$props']> = {}) {
  return mount(GrudgeOfferCard, {
    props: {
      taggerName: 'Bram',
      expiresAt: '2024-01-01T23:14:00Z',
      ...props,
    },
    ...withI18n(),
  })
}

describe('GrudgeOfferCard.vue', () => {
  beforeEach(() => {
    vi.useFakeTimers()
    vi.setSystemTime(new Date('2024-01-01T00:00:00Z'))
  })

  afterEach(() => {
    vi.useRealTimers()
  })

  describe('display', () => {
    it('names the tagger and asks the question', () => {
      const wrapper = mountCard()

      expect(wrapper.text()).toContain('Bram tagged you.')
      expect(wrapper.text()).toContain('Do you want revenge?')
      expect(wrapper.text()).toContain('Claim revenge on Bram')
      expect(wrapper.text()).toContain('Skip — normal assignment')

      wrapper.unmount()
    })

    it('shows the expiry in hours and minutes', () => {
      const wrapper = mountCard()

      expect(wrapper.find('[role="timer"]').text()).toBe(
        "Offer expires in 23h 14m — otherwise you'll get a normal assignment.",
      )

      wrapper.unmount()
    })

    it('drops to minutes and seconds in the final hour', () => {
      const wrapper = mountCard({ expiresAt: '2024-01-01T00:14:05Z' })

      expect(wrapper.find('[role="timer"]').text()).toContain('Offer expires in 14m 5s')

      wrapper.unmount()
    })

    it('shows the bonus points when the game defines them', () => {
      const wrapper = mountCard({ bonusPoints: 50 })

      expect(wrapper.text()).toContain('+50 bonus points if you complete it while behind.')

      wrapper.unmount()
    })

    it('falls back to a bonus line without a number', () => {
      const wrapper = mountCard({ bonusPoints: null })

      expect(wrapper.text()).toContain('Bonus points if you complete it while behind.')

      wrapper.unmount()
    })

    it('falls back to the tagger initial without an avatar', () => {
      const wrapper = mountCard()

      expect(wrapper.find('.grudge-avatar img').exists()).toBe(false)
      expect(wrapper.find('.grudge-avatar').text()).toBe('B')

      wrapper.unmount()
    })
  })

  describe('actions', () => {
    it('emits claim for the primary action', async () => {
      const wrapper = mountCard()

      await wrapper.findAll('.grudge-actions button')[0].trigger('click')

      expect(wrapper.emitted('claim')).toHaveLength(1)
      expect(wrapper.emitted('skip')).toBeUndefined()

      wrapper.unmount()
    })

    it('emits skip for the secondary action', async () => {
      const wrapper = mountCard()

      await wrapper.findAll('.grudge-actions button')[1].trigger('click')

      expect(wrapper.emitted('skip')).toHaveLength(1)
      expect(wrapper.emitted('claim')).toBeUndefined()

      wrapper.unmount()
    })

    it('blocks the other answer while one is in flight', () => {
      const wrapper = mountCard({ pendingAction: 'claim' })
      const [claimButton, skipButton] = wrapper.findAll('.grudge-actions button')

      expect(claimButton.attributes('disabled')).toBeDefined()
      expect(skipButton.attributes('disabled')).toBeDefined()

      wrapper.unmount()
    })
  })

  describe('countdown', () => {
    it('counts down each second', async () => {
      const wrapper = mountCard({ expiresAt: '2024-01-01T00:00:30Z' })
      expect(wrapper.find('[role="timer"]').text()).toContain('Offer expires in 30s')

      await vi.advanceTimersByTimeAsync(1000)

      expect(wrapper.find('[role="timer"]').text()).toContain('Offer expires in 29s')

      wrapper.unmount()
    })

    it('restarts when the deadline changes', async () => {
      const wrapper = mountCard({ expiresAt: '2024-01-01T00:00:30Z' })

      await wrapper.setProps({ expiresAt: '2024-01-01T00:10:00Z' })

      expect(wrapper.find('[role="timer"]').text()).toContain('Offer expires in 10m 0s')

      wrapper.unmount()
    })

    it('emits expired once when the offer runs out', async () => {
      const wrapper = mountCard({ expiresAt: '2024-01-01T00:00:02Z' })

      await vi.advanceTimersByTimeAsync(2000)
      await vi.advanceTimersByTimeAsync(5000)

      expect(wrapper.emitted('expired')).toHaveLength(1)

      wrapper.unmount()
    })

    it('emits expired once for a deadline that already passed', () => {
      const wrapper = mountCard({ expiresAt: '2023-12-31T23:00:00Z' })

      expect(wrapper.emitted('expired')).toHaveLength(1)

      wrapper.unmount()
    })

    it('clears the interval on unmount', () => {
      const wrapper = mountCard()
      expect(vi.getTimerCount()).toBe(1)

      wrapper.unmount()

      expect(vi.getTimerCount()).toBe(0)
    })
  })
})
