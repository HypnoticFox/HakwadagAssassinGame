import { beforeEach, describe, expect, it, vi } from 'vitest'
import { flushPromises, mount, type DOMWrapper, type VueWrapper } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'

import { api } from '@/api/client'
import { GameRole, GameStatus, type GameDto } from '@/types'
import CreateGameView from '@/views/CreateGameView.vue'
import { withI18n } from '../helpers/i18n'

vi.mock('@/api/client', () => ({
  api: {
    createGame: vi.fn(),
  },
}))

vi.mock('vue-router', () => ({
  useRouter: () => ({ push: vi.fn() }),
}))

function makeGame(): GameDto {
  return {
    id: 'g1',
    name: 'Reroll Game',
    inviteCode: 'CODE',
    status: GameStatus.NotStarted,
    createdAt: '2024-01-01T00:00:00Z',
    maxPlayers: 10,
    basePointsPerTag: 100,
    confirmationTimeout: '00:05:00',
    assignmentCooldownMinutes: 30,
    playerCount: 1,
    participantCount: 1,
    isParticipating: true,
    myRole: GameRole.Creator,
    safeTimeBlocks: [],
    maxRerollsPerPlayer: 4,
    comebackThresholdTags: 2,
    comebackBonusPoints: 50,
    comebackWindowHours: 12,
    revengeBonusPoints: 50,
    grudgeOfferExpiryHours: 24,
    finalStretchHours: 2,
  }
}

function inputByLabel(wrapper: VueWrapper, label: string): DOMWrapper<HTMLInputElement> {
  const group = wrapper
    .findAll('.input-wrapper')
    .find((candidate) => candidate.find('label').text().includes(label))
  if (!group) {
    throw new Error(`No input found for label "${label}"`)
  }
  return group.find('input') as DOMWrapper<HTMLInputElement>
}

describe('CreateGameView.vue', () => {
  beforeEach(() => {
    setActivePinia(createPinia())
    vi.clearAllMocks()
    vi.mocked(api.createGame).mockResolvedValue(makeGame())
  })

  it('sends the configured per-player reroll limit when creating a game', async () => {
    const wrapper = mount(CreateGameView, withI18n())
    await wrapper.find('input[type="text"]').setValue('Reroll Game')
    await wrapper.findAll('input[type="number"]').at(5)!.setValue('4')
    await wrapper.find('form').trigger('submit')
    await flushPromises()

    expect(api.createGame).toHaveBeenCalledWith(
      expect.objectContaining({
        name: 'Reroll Game',
        maxRerollsPerPlayer: 4,
      }),
    )

    wrapper.unmount()
  })

  it('shows the Dutch per-player reroll wording', () => {
    const wrapper = mount(CreateGameView, withI18n('nl'))

    expect(wrapper.text()).toContain('Opnieuw rollen per speler')

    wrapper.unmount()
  })

  it('renders the revenge and comeback settings with their defaults', () => {
    const wrapper = mount(CreateGameView, withI18n())

    expect(wrapper.text()).toContain('Revenge & comeback')
    expect(inputByLabel(wrapper, 'Behind threshold').element.value).toBe('3')
    expect(inputByLabel(wrapper, 'Comeback bonus').element.value).toBe('50')
    expect(inputByLabel(wrapper, 'Comeback window').element.value).toBe('12')
    expect(inputByLabel(wrapper, 'Revenge bonus').element.value).toBe('50')
    expect(inputByLabel(wrapper, 'Grudge offer expiry').element.value).toBe('24')
    expect(inputByLabel(wrapper, 'Final stretch').element.value).toBe('2')

    wrapper.unmount()
  })

  it('sends the configured revenge and comeback settings as numbers', async () => {
    const wrapper = mount(CreateGameView, withI18n())
    await wrapper.find('input[type="text"]').setValue('Revenge Game')
    await inputByLabel(wrapper, 'Behind threshold').setValue('4')
    await inputByLabel(wrapper, 'Comeback bonus').setValue('75')
    await inputByLabel(wrapper, 'Comeback window').setValue('6')
    await inputByLabel(wrapper, 'Revenge bonus').setValue('25')
    await inputByLabel(wrapper, 'Grudge offer expiry').setValue('12')
    await inputByLabel(wrapper, 'Final stretch').setValue('1')
    await wrapper.find('form').trigger('submit')
    await flushPromises()

    expect(api.createGame).toHaveBeenCalledWith(
      expect.objectContaining({
        comebackThresholdTags: 4,
        comebackBonusPoints: 75,
        comebackWindowHours: 6,
        revengeBonusPoints: 25,
        grudgeOfferExpiryHours: 12,
        finalStretchHours: 1,
      }),
    )

    wrapper.unmount()
  })

  it('sends the default revenge and comeback settings when they are left unchanged', async () => {
    const wrapper = mount(CreateGameView, withI18n())
    await wrapper.find('input[type="text"]').setValue('Default Revenge Game')
    await wrapper.find('form').trigger('submit')
    await flushPromises()

    expect(api.createGame).toHaveBeenCalledWith(
      expect.objectContaining({
        comebackThresholdTags: 3,
        comebackBonusPoints: 50,
        comebackWindowHours: 12,
        revengeBonusPoints: 50,
        grudgeOfferExpiryHours: 24,
        finalStretchHours: 2,
      }),
    )

    wrapper.unmount()
  })

  it('omits cleared revenge and comeback settings so the backend default applies', async () => {
    const wrapper = mount(CreateGameView, withI18n())
    await wrapper.find('input[type="text"]').setValue('Cleared Revenge Game')
    await inputByLabel(wrapper, 'Behind threshold').setValue('')
    await inputByLabel(wrapper, 'Final stretch').setValue('')
    await wrapper.find('form').trigger('submit')
    await flushPromises()

    expect(api.createGame).toHaveBeenCalledWith(
      expect.objectContaining({
        comebackThresholdTags: undefined,
        finalStretchHours: undefined,
      }),
    )

    wrapper.unmount()
  })

  it('shows the Dutch revenge and comeback wording', () => {
    const wrapper = mount(CreateGameView, withI18n('nl'))

    expect(wrapper.text()).toContain('Wraak & comeback')
    expect(wrapper.text()).toContain('Wraakbonus (punten)')

    wrapper.unmount()
  })
})
