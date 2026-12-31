import { beforeEach, describe, expect, it, vi } from 'vitest'
import { flushPromises, mount, type DOMWrapper, type VueWrapper } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'

import { api } from '@/api/client'
import { clearToasts } from '@/composables/useToast'
import Modal from '@/components/Modal.vue'
import GameAdminView from '@/views/GameAdminView.vue'
import { GameRole, GameStatus, type GameDto, type GamePlayerDto } from '@/types'
import { withI18n } from '../helpers/i18n'

vi.mock('@/api/client', () => ({
  api: {
    getToken: vi.fn(() => null),
    getGame: vi.fn(),
    getGamePlayers: vi.fn(),
    removeAdmin: vi.fn(),
    addAdmin: vi.fn(),
    updatePreStartSettings: vi.fn(),
  },
}))

vi.mock('@/composables/useSignalR', () => ({
  useGameSignalR: vi.fn(),
}))

vi.mock('@/composables/useSafeTime', () => ({
  formatTimeOfDay: vi.fn((iso: string) => iso),
  localTimeToDateTimeOffset: vi.fn((value: string) => value),
}))

vi.mock('vue-router', () => ({
  useRoute: () => ({ params: { id: 'g1' } }),
  useRouter: () => ({ push: vi.fn() }),
}))

function makeGame(overrides: Partial<GameDto> = {}): GameDto {
  return {
    id: 'g1',
    name: 'Test Game',
    inviteCode: 'ABC123',
    status: GameStatus.Active,
    createdAt: '2024-01-01T00:00:00Z',
    maxPlayers: 10,
    basePointsPerTag: 100,
    confirmationTimeout: '00:05:00',
    assignmentCooldownMinutes: 30,
    playerCount: 5,
    participantCount: 4,
    isParticipating: true,
    myRole: GameRole.Creator,
    safeTimeBlocks: [],
    maxRerollsPerPlayer: 2,
    comebackThresholdTags: 2,
    comebackBonusPoints: 50,
    comebackWindowHours: 12,
    revengeBonusPoints: 50,
    grudgeOfferExpiryHours: 24,
    finalStretchHours: 2,
    ...overrides,
  }
}

function makePlayer(overrides: Partial<GamePlayerDto> = {}): GamePlayerDto {
  return {
    playerId: 'p1',
    displayName: 'Player One',
    email: 'player1@example.com',
    role: GameRole.Player,
    ...overrides,
  }
}

beforeEach(() => {
  setActivePinia(createPinia())
  vi.clearAllMocks()
  clearToasts()

  vi.mocked(api.getGame).mockResolvedValue(makeGame())
  vi.mocked(api.getGamePlayers).mockResolvedValue([])
  vi.mocked(api.removeAdmin).mockResolvedValue(undefined)
  vi.mocked(api.addAdmin).mockResolvedValue(undefined)
  vi.mocked(api.updatePreStartSettings).mockResolvedValue(makeGame())
})

function findPreStartSection(wrapper: VueWrapper): DOMWrapper<Element> {
  const section = wrapper
    .findAll('.admin-card')
    .find((card) => card.text().includes('Game settings (before start)'))
  if (!section) {
    throw new Error('No pre-start settings section found')
  }
  return section
}

function findSettingsCard(wrapper: VueWrapper): DOMWrapper<Element> | undefined {
  return wrapper.findAll('.admin-card').find((card) => card.find('h2').text() === 'Settings')
}

function inputByLabelIn(section: DOMWrapper<Element>, label: string): DOMWrapper<HTMLInputElement> {
  const group = section
    .findAll('.input-wrapper')
    .find((candidate) => candidate.find('label').text().includes(label))
  if (!group) {
    throw new Error(`No input found for label "${label}"`)
  }
  return group.find('input') as DOMWrapper<HTMLInputElement>
}

async function mountView() {
  const wrapper = mount(GameAdminView, withI18n())
  await flushPromises()
  return wrapper
}

describe('GameAdminView.vue', () => {
  describe('Remove moderator confirmation', () => {
    function mockAdminGame() {
      vi.mocked(api.getGame).mockResolvedValue(
        makeGame({ myRole: GameRole.Creator, status: GameStatus.Active }),
      )
      vi.mocked(api.getGamePlayers).mockResolvedValue([
        makePlayer({ playerId: 'p1', displayName: 'Creator', role: GameRole.Creator }),
        makePlayer({ playerId: 'p2', displayName: 'Moderator', role: GameRole.CoAdmin }),
      ])
    }

    async function openRemoveModal(wrapper: Awaited<ReturnType<typeof mountView>>) {
      const removeButton = wrapper
        .findAll('.player-management-action')
        .find((button) => button.text() === 'Remove')
      expect(removeButton).toBeDefined()
      await removeButton!.trigger('click')
      await flushPromises()
    }

    it('opens a confirmation modal instead of removing the moderator immediately', async () => {
      mockAdminGame()

      const wrapper = await mountView()

      await openRemoveModal(wrapper)

      const modal = wrapper.findComponent(Modal)
      expect(modal.props('open')).toBe(true)
      expect(api.removeAdmin).not.toHaveBeenCalled()

      wrapper.unmount()
    })

    it('calls removeAdmin when the confirm button is clicked', async () => {
      mockAdminGame()

      const wrapper = await mountView()

      await openRemoveModal(wrapper)

      const footerButtons = document.body.querySelectorAll('.modal-footer button')
      expect(footerButtons).toHaveLength(2)
      ;(footerButtons[1] as HTMLElement).click()
      await flushPromises()

      expect(api.removeAdmin).toHaveBeenCalledWith('g1', 'p2')

      wrapper.unmount()
    })

    it('does not call removeAdmin when the cancel button is clicked', async () => {
      mockAdminGame()

      const wrapper = await mountView()

      await openRemoveModal(wrapper)

      const footerButtons = document.body.querySelectorAll('.modal-footer button')
      expect(footerButtons).toHaveLength(2)
      ;(footerButtons[0] as HTMLElement).click()
      await flushPromises()

      expect(api.removeAdmin).not.toHaveBeenCalled()

      wrapper.unmount()
    })
  })

  describe('pre-start settings', () => {
    function mockNotStartedGame(overrides: Partial<GameDto> = {}) {
      vi.mocked(api.getGame).mockResolvedValue(
        makeGame({ myRole: GameRole.Creator, status: GameStatus.NotStarted, ...overrides }),
      )
      vi.mocked(api.updatePreStartSettings).mockResolvedValue(
        makeGame({ myRole: GameRole.Creator, status: GameStatus.NotStarted, ...overrides }),
      )
    }

    it('is hidden when the game has started', async () => {
      vi.mocked(api.getGame).mockResolvedValue(
        makeGame({ myRole: GameRole.Creator, status: GameStatus.Active }),
      )

      const wrapper = await mountView()

      expect(wrapper.text()).not.toContain('Game settings (before start)')
      expect(findSettingsCard(wrapper)).toBeDefined()

      wrapper.unmount()
    })

    it('renders prefilled settings when the game has not started', async () => {
      mockNotStartedGame()

      const wrapper = await mountView()
      const section = findPreStartSection(wrapper)

      expect(wrapper.text()).toContain('Game settings (before start)')
      expect(findSettingsCard(wrapper)).toBeUndefined()
      expect(inputByLabelIn(section, 'Max players').element.value).toBe('10')
      expect(inputByLabelIn(section, 'Base points per tag').element.value).toBe('100')
      expect(inputByLabelIn(section, 'Confirmation timeout').element.value).toBe('5')
      expect(inputByLabelIn(section, 'Assignment cooldown').element.value).toBe('30')
      expect(inputByLabelIn(section, 'Condition rerolls per player').element.value).toBe('2')

      wrapper.unmount()
    })

    it('saves parsed numbers via the store', async () => {
      mockNotStartedGame()

      const wrapper = await mountView()
      const section = findPreStartSection(wrapper)

      await inputByLabelIn(section, 'Max players').setValue('12')
      await inputByLabelIn(section, 'Base points per tag').setValue('25')

      const saveButton = section.findAll('button').find((button) => button.text() === 'Save')
      expect(saveButton).toBeDefined()
      await saveButton!.trigger('click')
      await flushPromises()

      expect(api.updatePreStartSettings).toHaveBeenCalledWith(
        'g1',
        expect.objectContaining({ maxPlayers: 12, basePointsPerTag: 25 }),
      )

      wrapper.unmount()
    })
  })
})
