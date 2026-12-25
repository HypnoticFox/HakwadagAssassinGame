import { describe, it, expect } from 'vitest'
import { mount } from '@vue/test-utils'
import ConditionCard from '@/components/ConditionCard.vue'
import { ConditionType } from '@/types'
import { withI18n } from '../helpers/i18n'

describe('ConditionCard.vue', () => {
  describe('display text', () => {
    it('shows description when provided', () => {
      const wrapper = mount(ConditionCard, {
        props: {
          condition: {
            id: 'c1',
            type: ConditionType.Custom,
            description: 'Must be holding a coffee cup',
          },
        },
        ...withI18n(),
      })
      expect(wrapper.text()).toContain('Must be holding a coffee cup')
    })

    it('shows auto-generated text for WithSpecificPerson', () => {
      const wrapper = mount(ConditionCard, {
        props: {
          condition: {
            id: 'c1',
            type: ConditionType.WithSpecificPerson,
            description: '',
            targetPersonName: 'Bob',
          },
        },
        ...withI18n(),
      })
      expect(wrapper.text()).toContain('With Bob')
    })

    it('shows resolved player name instead of description with GUID', () => {
      const wrapper = mount(ConditionCard, {
        props: {
          condition: {
            id: 'c1',
            type: ConditionType.WithSpecificPerson,
            description: 'With specific person (b7a3c9f0-4d1e-4a5b-9c2d-8e6f1a0b3c4d)',
            targetPersonName: 'Bob',
          },
        },
        ...withI18n(),
      })
      expect(wrapper.text()).toContain('With Bob')
      expect(wrapper.text()).not.toContain('b7a3c9f0')
    })

    it('shows fallback for WithSpecificPerson without name', () => {
      const wrapper = mount(ConditionCard, {
        props: {
          condition: {
            id: 'c1',
            type: ConditionType.WithSpecificPerson,
            description: '',
          },
        },
        ...withI18n(),
      })
      expect(wrapper.text()).toContain('With a specific person')
    })

    it('shows auto-generated text for Alone', () => {
      const wrapper = mount(ConditionCard, {
        props: {
          condition: {
            id: 'c1',
            type: ConditionType.Alone,
            description: 'Alone',
          },
        },
        ...withI18n(),
      })
      expect(wrapper.text()).toContain('Target is alone')
    })

    it('ignores backend description for Alone (regression: untranslated text leaked through)', () => {
      const wrapper = mount(ConditionCard, {
        props: {
          condition: {
            id: 'c1',
            type: ConditionType.Alone,
            description: 'Alone',
          },
        },
        ...withI18n(),
      })
      expect(wrapper.find('.condition-card__description').text()).toBe('Target is alone')
    })

    it('shows auto-generated text for WithXPeople', () => {
      const wrapper = mount(ConditionCard, {
        props: {
          condition: {
            id: 'c1',
            type: ConditionType.WithXPeople,
            description: 'With at least 3 people',
            minPeople: 3,
          },
        },
        ...withI18n(),
      })
      expect(wrapper.text()).toContain('With at least 3 other people')
    })

    it('ignores backend description for WithXPeople (regression)', () => {
      const wrapper = mount(ConditionCard, {
        props: {
          condition: {
            id: 'c1',
            type: ConditionType.WithXPeople,
            description: 'With at least 2 people',
            minPeople: 3,
          },
        },
        ...withI18n(),
      })
      expect(wrapper.find('.condition-card__description').text()).toBe(
        'With at least 3 other people',
      )
    })

    it('shows auto-generated text for WithXPeople without minPeople', () => {
      const wrapper = mount(ConditionCard, {
        props: {
          condition: {
            id: 'c1',
            type: ConditionType.WithXPeople,
            description: 'With at least 2 people',
          },
        },
        ...withI18n(),
      })
      expect(wrapper.text()).toContain('With at least 2 other people')
    })

    it('shows auto-generated text for MundaneAction', () => {
      const wrapper = mount(ConditionCard, {
        props: {
          condition: {
            id: 'c1',
            type: ConditionType.MundaneAction,
            description: 'eating',
            action: 'eating',
          },
        },
        ...withI18n(),
      })
      expect(wrapper.text()).toContain('While target is eating')
    })

    it('translates a known action in the selected locale', () => {
      const wrapper = mount(ConditionCard, {
        props: {
          condition: {
            id: 'c1',
            type: ConditionType.MundaneAction,
            description: 'walking',
            action: 'walking',
          },
        },
        ...withI18n('nl'),
      })
      expect(wrapper.find('.condition-card__description').text()).toBe(
        'Terwijl het doelwit aan het wandelen is',
      )
    })

    it('translates a known action in English', () => {
      const wrapper = mount(ConditionCard, {
        props: {
          condition: {
            id: 'c1',
            type: ConditionType.MundaneAction,
            description: 'walking',
            action: 'walking',
          },
        },
        ...withI18n('en'),
      })
      expect(wrapper.find('.condition-card__description').text()).toBe('While target is walking')
    })

    it('shows an unknown action as stored', () => {
      const wrapper = mount(ConditionCard, {
        props: {
          condition: {
            id: 'c1',
            type: ConditionType.MundaneAction,
            description: 'holding a lantern',
            action: 'holding a lantern',
          },
        },
        ...withI18n('nl'),
      })
      expect(wrapper.find('.condition-card__description').text()).toBe(
        'Terwijl het doelwit holding a lantern',
      )
    })

    it('ignores backend description for MundaneAction (regression)', () => {
      const wrapper = mount(ConditionCard, {
        props: {
          condition: {
            id: 'c1',
            type: ConditionType.MundaneAction,
            description: 'eating',
            action: 'eating',
          },
        },
        ...withI18n(),
      })
      expect(wrapper.find('.condition-card__description').text()).toBe('While target is eating')
    })

    it('shows fallback for MundaneAction without action', () => {
      const wrapper = mount(ConditionCard, {
        props: {
          condition: {
            id: 'c1',
            type: ConditionType.MundaneAction,
            description: 'walking',
          },
        },
        ...withI18n(),
      })
      expect(wrapper.text()).toContain('While target is doing something')
    })

    it('shows custom description for Custom', () => {
      const wrapper = mount(ConditionCard, {
        props: {
          condition: {
            id: 'c1',
            type: ConditionType.Custom,
            description: 'Must be holding a coffee cup',
          },
        },
        ...withI18n(),
      })
      expect(wrapper.text()).toContain('Must be holding a coffee cup')
    })

    it('shows fallback for Custom without description', () => {
      const wrapper = mount(ConditionCard, {
        props: {
          condition: {
            id: 'c1',
            type: ConditionType.Custom,
            description: '',
          },
        },
        ...withI18n(),
      })
      expect(wrapper.text()).toContain('Custom condition')
    })
  })

  describe('type label', () => {
    it('shows type label for custom condition', () => {
      const wrapper = mount(ConditionCard, {
        props: {
          condition: {
            id: 'c1',
            type: ConditionType.Custom,
            description: 'Something custom',
          },
        },
        ...withI18n(),
      })
      expect(wrapper.find('.condition-card__type').text()).toBe('Custom')
    })

    it('shows type label for alone condition', () => {
      const wrapper = mount(ConditionCard, {
        props: {
          condition: {
            id: 'c2',
            type: ConditionType.Alone,
            description: '',
          },
        },
        ...withI18n(),
      })
      expect(wrapper.find('.condition-card__type').text()).toBe('Alone')
    })
  })

  describe('selectable mode', () => {
    it('has condition-card--selectable class when selectable', () => {
      const wrapper = mount(ConditionCard, {
        props: {
          condition: {
            id: 'c1',
            type: ConditionType.Custom,
            description: 'Do something',
          },
          selectable: true,
        },
        ...withI18n(),
      })
      expect(wrapper.classes()).toContain('condition-card--selectable')
    })

    it('does not have selectable class by default', () => {
      const wrapper = mount(ConditionCard, {
        props: {
          condition: {
            id: 'c1',
            type: ConditionType.Custom,
            description: 'Do something',
          },
        },
        ...withI18n(),
      })
      expect(wrapper.classes()).not.toContain('condition-card--selectable')
    })

    it('has selected class when selected', () => {
      const wrapper = mount(ConditionCard, {
        props: {
          condition: {
            id: 'c1',
            type: ConditionType.Custom,
            description: 'Do something',
          },
          selectable: true,
          selected: true,
        },
        ...withI18n(),
      })
      expect(wrapper.classes()).toContain('condition-card--selected')
    })

    it('does not have selected class when not selected', () => {
      const wrapper = mount(ConditionCard, {
        props: {
          condition: {
            id: 'c1',
            type: ConditionType.Custom,
            description: 'Do something',
          },
          selectable: true,
          selected: false,
        },
        ...withI18n(),
      })
      expect(wrapper.classes()).not.toContain('condition-card--selected')
    })
  })

  describe('select event', () => {
    it('emits select with condition id when selectable and clicked', async () => {
      const wrapper = mount(ConditionCard, {
        props: {
          condition: {
            id: 'c1',
            type: ConditionType.Custom,
            description: 'Do something',
          },
          selectable: true,
        },
        ...withI18n(),
      })
      await wrapper.trigger('click')
      expect(wrapper.emitted('select')).toHaveLength(1)
      expect(wrapper.emitted('select')![0]).toEqual(['c1'])
    })

    it('does not emit select when not selectable', async () => {
      const wrapper = mount(ConditionCard, {
        props: {
          condition: {
            id: 'c1',
            type: ConditionType.Custom,
            description: 'Do something',
          },
        },
        ...withI18n(),
      })
      await wrapper.trigger('click')
      expect(wrapper.emitted('select')).toBeUndefined()
    })
  })
})
