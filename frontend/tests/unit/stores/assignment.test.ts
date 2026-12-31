import { describe, it, expect, beforeEach, vi } from 'vitest'
import { setActivePinia, createPinia } from 'pinia'
import { useAssignmentStore } from '@/stores/assignment'
import { api } from '@/api/client'
import type { AssignmentDto } from '@/types'

vi.mock('@/api/client', () => ({
  api: {
    getMyAssignment: vi.fn(),
    rerollConditions: vi.fn(),
    getNextAssignmentAvailability: vi.fn(),
    switchToRevenge: vi.fn(),
    claimRevenge: vi.fn(),
    claimNormal: vi.fn(),
    abandonAssignment: vi.fn(),
  },
}))

function makeAssignment(overrides: Partial<AssignmentDto> = {}): AssignmentDto {
  return {
    id: 'a1',
    target: { id: 't1', displayName: 'Target' },
    conditions: [{ id: 'c1', type: 0, description: 'With someone' }],
    assignedAt: '2024-01-01T00:00:00Z',
    rerollsRemaining: 2,
    isRevenge: false,
    canSwitchToRevenge: false,
    revengeTarget: null,
    ...overrides,
  }
}

beforeEach(() => {
  setActivePinia(createPinia())
  vi.clearAllMocks()
})

describe('assignment store', () => {
  describe('initial state', () => {
    it('has default values', () => {
      const store = useAssignmentStore()
      expect(store.currentAssignment).toBeNull()
      expect(store.nextAvailability).toBeNull()
      expect(store.isLoading).toBe(false)
      expect(store.error).toBeNull()
    })
  })

  describe('loadAssignment', () => {
    it('sets assignment on success', async () => {
      const assignment = makeAssignment()
      vi.mocked(api.getMyAssignment).mockResolvedValue(assignment)
      const store = useAssignmentStore()

      const result = await store.loadAssignment('g1')

      expect(result).toStrictEqual(assignment)
      expect(store.currentAssignment).toStrictEqual(assignment)
      expect(store.isLoading).toBe(false)
    })

    it('sets currentAssignment to null when api returns null', async () => {
      vi.mocked(api.getMyAssignment).mockResolvedValue(null)
      const store = useAssignmentStore()

      const result = await store.loadAssignment('g1')

      expect(result).toBeNull()
      expect(store.currentAssignment).toBeNull()
    })

    it('sets error and rethrows on failure', async () => {
      vi.mocked(api.getMyAssignment).mockRejectedValue(new Error('Not found'))
      const store = useAssignmentStore()

      await expect(store.loadAssignment('g1')).rejects.toThrow('Not found')
      expect(store.error).toBe('Not found')
      expect(store.isLoading).toBe(false)
    })

    it('manages loading state', async () => {
      vi.mocked(api.getMyAssignment).mockResolvedValue(makeAssignment())
      const store = useAssignmentStore()

      const promise = store.loadAssignment('g1')
      expect(store.isLoading).toBe(true)
      await promise
      expect(store.isLoading).toBe(false)
    })
  })

  describe('rerollConditions', () => {
    it('updates the current assignment and remaining rerolls', async () => {
      const currentAssignment = makeAssignment()
      const rerolledAssignment = makeAssignment({
        conditions: [{ id: 'c2', type: 0, description: 'A new condition' }],
        rerollsRemaining: 1,
      })
      vi.mocked(api.rerollConditions).mockResolvedValue(rerolledAssignment)
      const store = useAssignmentStore()
      store.setAssignment(currentAssignment)

      const result = await store.rerollConditions('g1')

      expect(api.rerollConditions).toHaveBeenCalledWith('g1')
      expect(result).toStrictEqual(rerolledAssignment)
      expect(store.currentAssignment).toStrictEqual(rerolledAssignment)
      expect(store.isLoading).toBe(false)
    })
  })

  describe('switchToRevenge', () => {
    it('updates the current assignment and clears the pending availability state', async () => {
      const revengeAssignment = makeAssignment({
        id: 'a2',
        isRevenge: true,
        target: { id: 't2', displayName: 'Tagger' },
      })
      vi.mocked(api.switchToRevenge).mockResolvedValue(revengeAssignment)
      const store = useAssignmentStore()
      store.setAssignment(makeAssignment({ canSwitchToRevenge: true }))
      store.nextAvailability = { availableAt: '2024-01-01T00:30:00Z' }

      const result = await store.switchToRevenge('g1')

      expect(api.switchToRevenge).toHaveBeenCalledWith('g1', undefined)
      expect(result).toStrictEqual(revengeAssignment)
      expect(store.currentAssignment).toStrictEqual(revengeAssignment)
      expect(store.nextAvailability).toBeNull()
      expect(store.isLoading).toBe(false)
    })

    it('switches to the picked tagger', async () => {
      const revengeAssignment = makeAssignment({ id: 'a2', isRevenge: true })
      vi.mocked(api.switchToRevenge).mockResolvedValue(revengeAssignment)
      const store = useAssignmentStore()

      await store.switchToRevenge('g1', 'p8')

      expect(api.switchToRevenge).toHaveBeenCalledWith('g1', 'p8')
      expect(store.currentAssignment).toStrictEqual(revengeAssignment)
    })

    it('sets error and rethrows on failure', async () => {
      vi.mocked(api.switchToRevenge).mockRejectedValue(new Error('Not allowed'))
      const store = useAssignmentStore()

      await expect(store.switchToRevenge('g1')).rejects.toThrow('Not allowed')
      expect(store.error).toBe('Not allowed')
      expect(store.isLoading).toBe(false)
    })
  })

  describe('claimRevenge', () => {
    it('updates the current assignment and clears the grudge offer state', async () => {
      const revengeAssignment = makeAssignment({ id: 'a2', isRevenge: true })
      vi.mocked(api.claimRevenge).mockResolvedValue(revengeAssignment)
      const store = useAssignmentStore()
      store.nextAvailability = {
        availableAt: '2024-01-01T00:30:00Z',
        grudgeOffer: {
          candidates: [
            { id: 'p2', displayName: 'Tagger', lastTaggedAt: '2024-01-01T00:00:00Z' },
            { id: 'p3', displayName: 'Other', lastTaggedAt: '2023-12-31T00:00:00Z' },
          ],
          offeredAt: '2024-01-01T00:00:00Z',
          expiresAt: '2024-01-01T00:30:00Z',
        },
      }

      const result = await store.claimRevenge('g1')

      expect(api.claimRevenge).toHaveBeenCalledWith('g1', undefined)
      expect(result).toStrictEqual(revengeAssignment)
      expect(store.currentAssignment).toStrictEqual(revengeAssignment)
      expect(store.nextAvailability).toBeNull()
      expect(store.isLoading).toBe(false)
    })

    it('claims revenge on the picked candidate', async () => {
      const revengeAssignment = makeAssignment({ id: 'a2', isRevenge: true })
      vi.mocked(api.claimRevenge).mockResolvedValue(revengeAssignment)
      const store = useAssignmentStore()

      await store.claimRevenge('g1', 'p3')

      expect(api.claimRevenge).toHaveBeenCalledWith('g1', 'p3')
      expect(store.currentAssignment).toStrictEqual(revengeAssignment)
      expect(store.nextAvailability).toBeNull()
    })

    it('sets error and rethrows on failure', async () => {
      vi.mocked(api.claimRevenge).mockRejectedValue(new Error('Offer expired'))
      const store = useAssignmentStore()

      await expect(store.claimRevenge('g1')).rejects.toThrow('Offer expired')
      expect(store.error).toBe('Offer expired')
      expect(store.isLoading).toBe(false)
    })
  })

  describe('claimNormal', () => {
    it('updates the current assignment and clears the grudge offer state', async () => {
      const normalAssignment = makeAssignment({ id: 'a2' })
      vi.mocked(api.claimNormal).mockResolvedValue(normalAssignment)
      const store = useAssignmentStore()
      store.nextAvailability = {
        availableAt: '2024-01-01T00:30:00Z',
        grudgeOffer: {
          candidates: [{ id: 'p2', displayName: 'Tagger', lastTaggedAt: '2024-01-01T00:00:00Z' }],
          offeredAt: '2024-01-01T00:00:00Z',
          expiresAt: '2024-01-01T00:30:00Z',
        },
      }

      const result = await store.claimNormal('g1')

      expect(api.claimNormal).toHaveBeenCalledWith('g1')
      expect(result).toStrictEqual(normalAssignment)
      expect(store.currentAssignment).toStrictEqual(normalAssignment)
      expect(store.nextAvailability).toBeNull()
      expect(store.isLoading).toBe(false)
    })

    it('sets error and rethrows on failure', async () => {
      vi.mocked(api.claimNormal).mockRejectedValue(new Error('No offer'))
      const store = useAssignmentStore()

      await expect(store.claimNormal('g1')).rejects.toThrow('No offer')
      expect(store.error).toBe('No offer')
      expect(store.isLoading).toBe(false)
    })
  })

  describe('abandonAssignment', () => {
    it('clears the assignment and refreshes the cooldown', async () => {
      vi.mocked(api.abandonAssignment).mockResolvedValue(undefined)
      vi.mocked(api.getNextAssignmentAvailability).mockResolvedValue({
        availableAt: '2024-01-01T00:30:00Z',
      })
      const store = useAssignmentStore()
      store.setAssignment(makeAssignment())

      await store.abandonAssignment('g1')

      expect(api.abandonAssignment).toHaveBeenCalledWith('g1')
      expect(api.getNextAssignmentAvailability).toHaveBeenCalledWith('g1')
      expect(store.currentAssignment).toBeNull()
      expect(store.nextAvailability).toStrictEqual({ availableAt: '2024-01-01T00:30:00Z' })
      expect(store.isLoading).toBe(false)
    })

    it('sets error and rethrows on failure', async () => {
      vi.mocked(api.abandonAssignment).mockRejectedValue(new Error('No assignment'))
      const store = useAssignmentStore()

      await expect(store.abandonAssignment('g1')).rejects.toThrow('No assignment')
      expect(store.error).toBe('No assignment')
      expect(store.isLoading).toBe(false)
    })
  })

  describe('loadNextAvailability', () => {
    it('sets nextAvailability on success', async () => {
      const availability = { availableAt: '2024-01-01T00:30:00Z' }
      vi.mocked(api.getNextAssignmentAvailability).mockResolvedValue(availability)
      const store = useAssignmentStore()

      const result = await store.loadNextAvailability('g1')

      expect(result).toStrictEqual(availability)
      expect(store.nextAvailability).toStrictEqual(availability)
      expect(store.isLoading).toBe(false)
    })

    it('sets nextAvailability with null availableAt when api returns null', async () => {
      vi.mocked(api.getNextAssignmentAvailability).mockResolvedValue({ availableAt: null })
      const store = useAssignmentStore()

      await store.loadNextAvailability('g1')

      expect(store.nextAvailability).toStrictEqual({ availableAt: null })
    })

    it('sets error and rethrows on failure', async () => {
      vi.mocked(api.getNextAssignmentAvailability).mockRejectedValue(new Error('Server error'))
      const store = useAssignmentStore()

      await expect(store.loadNextAvailability('g1')).rejects.toThrow('Server error')
      expect(store.error).toBe('Server error')
      expect(store.isLoading).toBe(false)
    })

    it('manages loading state', async () => {
      vi.mocked(api.getNextAssignmentAvailability).mockResolvedValue({ availableAt: null })
      const store = useAssignmentStore()

      const promise = store.loadNextAvailability('g1')
      expect(store.isLoading).toBe(true)
      await promise
      expect(store.isLoading).toBe(false)
    })
  })

  describe('setAssignment', () => {
    it('sets the assignment', () => {
      const store = useAssignmentStore()
      const assignment = makeAssignment()
      store.setAssignment(assignment)
      expect(store.currentAssignment).toStrictEqual(assignment)
    })

    it('sets assignment to null', () => {
      const store = useAssignmentStore()
      store.currentAssignment = makeAssignment()
      store.setAssignment(null)
      expect(store.currentAssignment).toBeNull()
    })
  })

  describe('clearAssignment', () => {
    it('clears the assignment and next availability', () => {
      const store = useAssignmentStore()
      store.currentAssignment = makeAssignment()
      store.nextAvailability = { availableAt: '2024-01-01T00:30:00Z' }
      store.clearAssignment()
      expect(store.currentAssignment).toBeNull()
      expect(store.nextAvailability).toBeNull()
    })
  })
})
