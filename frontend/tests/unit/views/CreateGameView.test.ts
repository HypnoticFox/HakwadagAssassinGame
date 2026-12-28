import { beforeEach, describe, expect, it, vi } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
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
})
