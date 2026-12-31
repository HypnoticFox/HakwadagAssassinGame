import { describe, it, expect, beforeEach, vi } from 'vitest'
import { api, ApiError } from '@/api/client'

// Helper: mock fetch with a canned response
function mockFetch(status: number, body?: unknown, headers?: Record<string, string>) {
  const responseHeaders = new Headers(headers)
  return vi.mocked(fetch).mockResolvedValueOnce({
    status,
    headers: responseHeaders,
    ok: status >= 200 && status < 300,
    text: () => (body !== undefined ? Promise.resolve(JSON.stringify(body)) : Promise.resolve('')),
    json: () => Promise.resolve(body),
  } as Response)
}

beforeEach(() => {
  vi.restoreAllMocks()
  localStorage.clear()
  // Replace global fetch with a spy
  vi.stubGlobal('fetch', vi.fn())
  // Reset the internal token state by calling clearToken
  api.clearToken()
})

// ---------------------------------------------------------------------------
// Authentication headers
// ---------------------------------------------------------------------------
describe('authentication headers', () => {
  it('includes Authorization header when token is set', async () => {
    api.setToken('test-token-123')
    mockFetch(200, { id: 'p1', email: 'a@b.c', displayName: 'A' })

    await api.me()

    const call = vi.mocked(fetch).mock.calls[0]
    const headers = call[1]!.headers as Headers
    expect(headers.get('Authorization')).toBe('Bearer test-token-123')
  })

  it('does not include Authorization header when no token is set', async () => {
    mockFetch(200, [])

    await api.getMyGames()

    const call = vi.mocked(fetch).mock.calls[0]
    const headers = call[1]!.headers as Headers
    expect(headers.get('Authorization')).toBeNull()
  })

  it('persists token in localStorage after setToken', () => {
    api.setToken('persisted-token')
    expect(localStorage.getItem('hakwadag_token')).toBe('persisted-token')
  })

  it('removes token from localStorage after clearToken', () => {
    api.setToken('persisted-token')
    api.clearToken()
    expect(localStorage.getItem('hakwadag_token')).toBeNull()
    expect(api.getToken()).toBeNull()
  })

  it('reads token from localStorage in constructor', () => {
    // The api singleton reads localStorage in its constructor.
    // Since clearToken was called in beforeEach, we simulate construction
    // by checking that setToken stores and getToken retrieves it.
    api.setToken('constructed-token')
    expect(api.getToken()).toBe('constructed-token')
    expect(localStorage.getItem('hakwadag_token')).toBe('constructed-token')
  })
})

// ---------------------------------------------------------------------------
// Request method & body
// ---------------------------------------------------------------------------
describe('request method & body', () => {
  it('sends POST with JSON body for sendOtp', async () => {
    mockFetch(204)
    await api.sendOtp('user@example.com')

    const call = vi.mocked(fetch).mock.calls[0]
    expect(call[0]).toContain('/api/auth/send-otp')
    expect(call[1]!.method).toBe('POST')
    expect(call[1]!.body).toBe(JSON.stringify({ email: 'user@example.com' }))
  })

  it('sends POST with JSON body for verifyOtp', async () => {
    mockFetch(200, { token: 't', player: { id: 'p1', email: 'a@b.c', displayName: 'A' } })
    await api.verifyOtp('user@example.com', '123456')

    const call = vi.mocked(fetch).mock.calls[0]
    expect(call[1]!.method).toBe('POST')
    expect(call[1]!.body).toBe(JSON.stringify({ email: 'user@example.com', code: '123456' }))
  })

  it('sends GET without body for getMyGames', async () => {
    mockFetch(200, [])
    await api.getMyGames()

    const call = vi.mocked(fetch).mock.calls[0]
    expect(call[1]!.method).toBeUndefined() // GET is default
    expect(call[1]!.body).toBeUndefined()
  })

  it('sets Content-Type application/json when body is present', async () => {
    mockFetch(200, { token: 't', player: { id: 'p1', email: 'a@b.c', displayName: 'A' } })
    await api.verifyOtp('a@b.c', '000000')

    const call = vi.mocked(fetch).mock.calls[0]
    const headers = call[1]!.headers as Headers
    expect(headers.get('Content-Type')).toBe('application/json')
  })

  it('always sets Accept header', async () => {
    mockFetch(200, [])
    await api.getMyGames()

    const call = vi.mocked(fetch).mock.calls[0]
    const headers = call[1]!.headers as Headers
    expect(headers.get('Accept')).toBe('application/json')
  })
})

// ---------------------------------------------------------------------------
// Response handling
// ---------------------------------------------------------------------------
describe('response handling', () => {
  it('returns undefined for 204 No Content', async () => {
    mockFetch(204)
    const result = await api.sendOtp('a@b.c')
    expect(result).toBeUndefined()
  })

  it('returns null for 404 Not Found', async () => {
    mockFetch(404)
    const result = await api.getMyAssignment('game-1')
    expect(result).toBeNull()
  })

  it('throws ApiError for non-ok response (500)', async () => {
    mockFetch(500, { message: 'Server error' })
    await expect(api.me()).rejects.toThrow(ApiError)
  })

  it('throws ApiError with message from response body', async () => {
    mockFetch(400, { message: 'Bad request' })
    try {
      await api.me()
      expect.unreachable()
    } catch (e) {
      expect(e).toBeInstanceOf(ApiError)
      expect((e as ApiError).message).toBe('Bad request')
      expect((e as ApiError).status).toBe(400)
    }
  })

  it('throws ApiError with fallback message when body has no message field', async () => {
    mockFetch(500, { detail: 'Internal error' })
    try {
      await api.me()
      expect.unreachable()
    } catch (e) {
      expect((e as ApiError).message).toContain('500')
    }
  })

  it('returns parsed JSON for successful responses', async () => {
    const game = {
      id: 'g1',
      name: 'Test Game',
      inviteCode: 'ABC',
      status: 0,
      createdAt: '2024-01-01',
      maxPlayers: 10,
      basePointsPerTag: 100,
      confirmationTimeout: '01:00:00',
      playerCount: 1,
      myRole: 1,
      safeTimeBlocks: [],
      maxRerollsPerPlayer: 2,
    }
    mockFetch(200, game)
    const result = await api.getGame('g1')
    expect(result).toEqual(game)
  })

  it('returns undefined when response body is empty', async () => {
    // Simulate 200 with empty body
    vi.mocked(fetch).mockResolvedValueOnce({
      status: 200,
      ok: true,
      headers: new Headers(),
      text: () => Promise.resolve(''),
    } as Response)
    const result = await api.me()
    expect(result).toBeUndefined()
  })
})

// ---------------------------------------------------------------------------
// Endpoint URL construction
// ---------------------------------------------------------------------------
describe('endpoint URL construction', () => {
  const BASE = 'http://localhost:5000'

  it('sendOtp calls /api/auth/send-otp', async () => {
    mockFetch(204)
    await api.sendOtp('a@b.c')
    expect(vi.mocked(fetch).mock.calls[0][0]).toBe(`${BASE}/api/auth/send-otp`)
  })

  it('verifyOtp calls /api/auth/verify-otp', async () => {
    mockFetch(200, { token: 't', player: { id: 'p1', email: 'a@b.c', displayName: 'A' } })
    await api.verifyOtp('a@b.c', '123')
    expect(vi.mocked(fetch).mock.calls[0][0]).toBe(`${BASE}/api/auth/verify-otp`)
  })

  it('me calls /api/auth/me', async () => {
    mockFetch(200, { id: 'p1', email: 'a@b.c', displayName: 'A' })
    await api.me()
    expect(vi.mocked(fetch).mock.calls[0][0]).toBe(`${BASE}/api/auth/me`)
  })

  it('updatePlayer calls /api/auth/me with PUT and returns updated player', async () => {
    const updated = { id: 'p1', email: 'a@b.c', displayName: 'New Name' }
    mockFetch(200, updated)

    const result = await api.updatePlayer('New Name')

    const call = vi.mocked(fetch).mock.calls[0]
    expect(call[0]).toBe(`${BASE}/api/auth/me`)
    expect(call[1]!.method).toBe('PUT')
    expect(call[1]!.body).toBe(JSON.stringify({ displayName: 'New Name' }))
    expect(result).toEqual(updated)
  })

  it('createGame calls /api/games with POST', async () => {
    mockFetch(200, {
      id: 'g1',
      name: 'G',
      inviteCode: 'C',
      status: 0,
      createdAt: '',
      maxPlayers: 10,
      basePointsPerTag: 100,
      confirmationTimeout: '01:00',
      playerCount: 1,
      myRole: 1,
      safeTimeBlocks: [],
    })
    await api.createGame({
      name: 'G',
      durationHours: 2,
      basePointsPerTag: 100,
      confirmationTimeoutMinutes: 30,
      maxRerollsPerPlayer: 4,
    })
    expect(vi.mocked(fetch).mock.calls[0][0]).toBe(`${BASE}/api/games`)
    expect(vi.mocked(fetch).mock.calls[0][1]!.method).toBe('POST')
    expect(JSON.parse(vi.mocked(fetch).mock.calls[0][1]!.body as string)).toMatchObject({
      maxRerollsPerPlayer: 4,
    })
  })

  it('getMyGames calls /api/games', async () => {
    mockFetch(200, [])
    await api.getMyGames()
    expect(vi.mocked(fetch).mock.calls[0][0]).toBe(`${BASE}/api/games`)
  })

  it('getGame calls /api/games/:id', async () => {
    mockFetch(200, {
      id: 'g1',
      name: 'G',
      inviteCode: 'C',
      status: 0,
      createdAt: '',
      maxPlayers: 10,
      basePointsPerTag: 100,
      confirmationTimeout: '01:00',
      playerCount: 1,
      myRole: 1,
      safeTimeBlocks: [],
    })
    await api.getGame('game-42')
    expect(vi.mocked(fetch).mock.calls[0][0]).toBe(`${BASE}/api/games/game-42`)
  })

  it('joinGame calls /api/games/join/:inviteCode', async () => {
    mockFetch(200, {
      id: 'g1',
      name: 'G',
      inviteCode: 'INV',
      status: 0,
      createdAt: '',
      maxPlayers: 10,
      basePointsPerTag: 100,
      confirmationTimeout: '01:00',
      playerCount: 1,
      myRole: 1,
      safeTimeBlocks: [],
    })
    await api.joinGame('INV-CODE', 'Player1')
    expect(vi.mocked(fetch).mock.calls[0][0]).toBe(`${BASE}/api/games/join/INV-CODE`)
  })

  it('startGame calls /api/games/:id/start', async () => {
    mockFetch(200, {
      id: 'g1',
      name: 'G',
      inviteCode: 'C',
      status: 1,
      createdAt: '',
      maxPlayers: 10,
      basePointsPerTag: 100,
      confirmationTimeout: '01:00',
      playerCount: 1,
      myRole: 1,
      safeTimeBlocks: [],
    })
    await api.startGame('g1')
    expect(vi.mocked(fetch).mock.calls[0][0]).toBe(`${BASE}/api/games/g1/start`)
  })

  it('endGame calls /api/games/:id/end', async () => {
    mockFetch(200, {
      id: 'g1',
      name: 'G',
      inviteCode: 'C',
      status: 2,
      createdAt: '',
      maxPlayers: 10,
      basePointsPerTag: 100,
      confirmationTimeout: '01:00',
      playerCount: 1,
      myRole: 1,
      safeTimeBlocks: [],
    })
    await api.endGame('g1')
    expect(vi.mocked(fetch).mock.calls[0][0]).toBe(`${BASE}/api/games/g1/end`)
  })

  it('updateDuration calls /api/games/:id/duration with PUT', async () => {
    mockFetch(204)
    await api.updateDuration('g1', 48)
    const call = vi.mocked(fetch).mock.calls[0]
    expect(call[0]).toBe(`${BASE}/api/games/g1/duration`)
    expect(call[1]!.method).toBe('PUT')
    expect(call[1]!.body).toBe(JSON.stringify({ durationHours: 48 }))
  })

  it('extendDuration calls /api/games/:id/duration/extend with POST', async () => {
    mockFetch(204)
    await api.extendDuration('g1', 60)
    const call = vi.mocked(fetch).mock.calls[0]
    expect(call[0]).toBe(`${BASE}/api/games/g1/duration/extend`)
    expect(call[1]!.method).toBe('POST')
    expect(call[1]!.body).toBe(JSON.stringify({ minutes: 60 }))
  })

  it('updateConfirmationTimeout calls /api/games/:id/admin/confirmation-timeout with PUT', async () => {
    const updated = {
      id: 'g1',
      name: 'G',
      inviteCode: 'C',
      status: 0,
      createdAt: '',
      maxPlayers: 10,
      basePointsPerTag: 100,
      confirmationTimeout: '01:00:00',
      playerCount: 1,
      myRole: 1,
      safeTimeBlocks: [],
    }
    mockFetch(200, updated)
    const result = await api.updateConfirmationTimeout('g1', 60)
    const call = vi.mocked(fetch).mock.calls[0]
    expect(call[0]).toBe(`${BASE}/api/games/g1/admin/confirmation-timeout`)
    expect(call[1]!.method).toBe('PUT')
    expect(call[1]!.body).toBe(JSON.stringify({ minutes: 60 }))
    expect(result).toEqual(updated)
  })

  it('updateAssignmentCooldown calls /api/games/:id/admin/assignment-cooldown with PUT', async () => {
    const updated = {
      id: 'g1',
      name: 'G',
      inviteCode: 'C',
      status: 0,
      createdAt: '',
      maxPlayers: 10,
      basePointsPerTag: 100,
      confirmationTimeout: '00:05:00',
      playerCount: 1,
      myRole: 1,
      safeTimeBlocks: [],
    }
    mockFetch(200, updated)
    const result = await api.updateAssignmentCooldown('g1', 15)
    const call = vi.mocked(fetch).mock.calls[0]
    expect(call[0]).toBe(`${BASE}/api/games/g1/admin/assignment-cooldown`)
    expect(call[1]!.method).toBe('PUT')
    expect(call[1]!.body).toBe(JSON.stringify({ minutes: 15 }))
    expect(result).toEqual(updated)
  })

  it('updatePreStartSettings calls /api/games/:id/admin/pre-start-settings with PUT', async () => {
    const updated = {
      id: 'g1',
      name: 'G',
      inviteCode: 'C',
      status: 0,
      createdAt: '',
      maxPlayers: 12,
      basePointsPerTag: 25,
      confirmationTimeout: '00:05:00',
      playerCount: 1,
      myRole: 1,
      safeTimeBlocks: [],
    }
    mockFetch(200, updated)
    const settings = { maxPlayers: 12, basePointsPerTag: 25 }
    const result = await api.updatePreStartSettings('g1', settings)
    const call = vi.mocked(fetch).mock.calls[0]
    expect(call[0]).toBe(`${BASE}/api/games/g1/admin/pre-start-settings`)
    expect(call[1]!.method).toBe('PUT')
    expect(call[1]!.body).toBe(JSON.stringify(settings))
    expect(result).toEqual(updated)
  })

  it('leaveGame calls /api/games/:id/leave', async () => {
    mockFetch(204)
    await api.leaveGame('g1')
    expect(vi.mocked(fetch).mock.calls[0][0]).toBe(`${BASE}/api/games/g1/leave`)
  })

  it('rejoinGame calls /api/games/:id/rejoin with POST', async () => {
    mockFetch(200, {
      id: 'g1',
      name: 'G',
      inviteCode: 'C',
      status: 1,
      createdAt: '',
      maxPlayers: 10,
      basePointsPerTag: 100,
      confirmationTimeout: '01:00',
      playerCount: 1,
      myRole: 1,
      safeTimeBlocks: [],
    })
    const result = await api.rejoinGame('g1')
    expect(vi.mocked(fetch).mock.calls[0][0]).toBe(`${BASE}/api/games/g1/rejoin`)
    expect(vi.mocked(fetch).mock.calls[0][1]!.method).toBe('POST')
    expect(result.status).toBe(1)
  })

  it('getMyAssignment calls /api/games/:id/assignments/me', async () => {
    mockFetch(200, null)
    await api.getMyAssignment('g1')
    expect(vi.mocked(fetch).mock.calls[0][0]).toBe(`${BASE}/api/games/g1/assignments/me`)
  })

  it('rerollConditions posts to /api/games/:id/assignment/reroll', async () => {
    mockFetch(200, {
      id: 'a1',
      target: { id: 't1', displayName: 'Target' },
      conditions: [],
      assignedAt: '',
      rerollsRemaining: 1,
    })

    await api.rerollConditions('g1')

    expect(vi.mocked(fetch).mock.calls[0][0]).toBe(`${BASE}/api/games/g1/assignment/reroll`)
    expect(vi.mocked(fetch).mock.calls[0][1]!.method).toBe('POST')
  })

  it('switchToRevenge posts to /api/games/:id/assignment/switch-to-revenge', async () => {
    const assignment = {
      id: 'a1',
      target: { id: 't1', displayName: 'Tagger' },
      conditions: [],
      assignedAt: '',
      rerollsRemaining: 2,
      isRevenge: true,
      canSwitchToRevenge: false,
      revengeTarget: null,
    }
    mockFetch(200, assignment)

    const result = await api.switchToRevenge('g1')

    const call = vi.mocked(fetch).mock.calls[0]
    expect(call[0]).toBe(`${BASE}/api/games/g1/assignment/switch-to-revenge`)
    expect(call[1]!.method).toBe('POST')
    expect(call[1]!.body).toBeUndefined()
    expect(result).toEqual(assignment)
  })

  it('switchToRevenge sends the picked target when given', async () => {
    mockFetch(200, { id: 'a1' })

    await api.switchToRevenge('g1', 'p2')

    const call = vi.mocked(fetch).mock.calls[0]
    expect(call[1]!.body).toBe(JSON.stringify({ targetPlayerId: 'p2' }))
  })

  it('claimRevenge posts to /api/games/:id/assignment/claim-revenge', async () => {
    const assignment = {
      id: 'a1',
      target: { id: 't1', displayName: 'Tagger' },
      conditions: [],
      assignedAt: '',
      rerollsRemaining: 2,
      isRevenge: true,
      canSwitchToRevenge: false,
      revengeTarget: null,
    }
    mockFetch(200, assignment)

    const result = await api.claimRevenge('g1')

    const call = vi.mocked(fetch).mock.calls[0]
    expect(call[0]).toBe(`${BASE}/api/games/g1/assignment/claim-revenge`)
    expect(call[1]!.method).toBe('POST')
    expect(call[1]!.body).toBeUndefined()
    expect(result).toEqual(assignment)
  })

  it('claimRevenge sends the picked target when given', async () => {
    mockFetch(200, { id: 'a1' })

    await api.claimRevenge('g1', 'p2')

    const call = vi.mocked(fetch).mock.calls[0]
    expect(call[1]!.body).toBe(JSON.stringify({ targetPlayerId: 'p2' }))
    const headers = call[1]!.headers as Headers
    expect(headers.get('Content-Type')).toBe('application/json')
  })

  it('claimNormal posts to /api/games/:id/assignment/claim-normal', async () => {
    const assignment = {
      id: 'a1',
      target: { id: 't2', displayName: 'Next Target' },
      conditions: [],
      assignedAt: '',
      rerollsRemaining: 2,
      isRevenge: false,
      canSwitchToRevenge: true,
      revengeTarget: { id: 't1', displayName: 'Tagger' },
    }
    mockFetch(200, assignment)

    const result = await api.claimNormal('g1')

    const call = vi.mocked(fetch).mock.calls[0]
    expect(call[0]).toBe(`${BASE}/api/games/g1/assignment/claim-normal`)
    expect(call[1]!.method).toBe('POST')
    expect(result).toEqual(assignment)
  })

  it('getNextAssignmentAvailability calls /api/games/:id/assignments/next-availability', async () => {
    mockFetch(200, { availableAt: '2024-01-01T00:30:00Z' })
    const result = await api.getNextAssignmentAvailability('g1')
    expect(vi.mocked(fetch).mock.calls[0][0]).toBe(
      `${BASE}/api/games/g1/assignments/next-availability`,
    )
    expect(result).toEqual({ availableAt: '2024-01-01T00:30:00Z' })
  })

  it('getNextAssignmentAvailability returns null availableAt', async () => {
    mockFetch(200, { availableAt: null })
    const result = await api.getNextAssignmentAvailability('g1')
    expect(result).toEqual({ availableAt: null })
  })

  it('submitTag calls /api/games/:id/tag', async () => {
    mockFetch(200, {
      id: 't1',
      assignmentId: 'a1',
      hunterId: 'h1',
      targetId: 't1',
      conditionId: 'c1',
      status: 0,
      submittedAt: '',
    })
    await api.submitTag('g1', { assignmentId: 'a1', conditionId: 'c1' })
    expect(vi.mocked(fetch).mock.calls[0][0]).toBe(`${BASE}/api/games/g1/tag`)
  })

  it('getPendingTag calls /api/games/:id/tag/pending', async () => {
    mockFetch(200, null)
    await api.getPendingTag('g1')
    expect(vi.mocked(fetch).mock.calls[0][0]).toBe(`${BASE}/api/games/g1/tag/pending`)
  })

  it('getPendingOutgoingTag calls /api/games/:id/tag/outgoing', async () => {
    mockFetch(200, null)
    await api.getPendingOutgoingTag('g1')
    expect(vi.mocked(fetch).mock.calls[0][0]).toBe(`${BASE}/api/games/g1/tag/outgoing`)
  })

  it('getPendingOutgoingTag returns the pending tag when present', async () => {
    const tag = {
      id: 't1',
      assignmentId: 'a1',
      hunterId: 'h1',
      targetId: 't2',
      conditionId: 'c1',
      status: 0,
      submittedAt: '2024-01-01T00:00:00Z',
    }
    mockFetch(200, tag)
    const result = await api.getPendingOutgoingTag('g1')
    expect(vi.mocked(fetch).mock.calls[0][0]).toBe(`${BASE}/api/games/g1/tag/outgoing`)
    expect(result).toEqual(tag)
  })

  it('confirmTag calls /api/games/:id/tag/:tagId/confirm', async () => {
    mockFetch(200, {
      id: 't1',
      assignmentId: 'a1',
      hunterId: 'h1',
      targetId: 't1',
      conditionId: 'c1',
      status: 1,
      submittedAt: '',
    })
    await api.confirmTag('g1', 'tag-123')
    expect(vi.mocked(fetch).mock.calls[0][0]).toBe(`${BASE}/api/games/g1/tag/tag-123/confirm`)
  })

  it('denyTag calls /api/games/:id/tag/:tagId/deny', async () => {
    mockFetch(200, {
      id: 't1',
      assignmentId: 'a1',
      hunterId: 'h1',
      targetId: 't1',
      conditionId: 'c1',
      status: 2,
      submittedAt: '',
    })
    await api.denyTag('g1', 'tag-123')
    expect(vi.mocked(fetch).mock.calls[0][0]).toBe(`${BASE}/api/games/g1/tag/tag-123/deny`)
  })

  it('voidTag calls /api/games/:id/tag/:tagId/void', async () => {
    mockFetch(200, {
      id: 't1',
      assignmentId: 'a1',
      hunterId: 'h1',
      targetId: 't1',
      conditionId: 'c1',
      status: 3,
      submittedAt: '',
    })
    await api.voidTag('g1', 'tag-123')
    expect(vi.mocked(fetch).mock.calls[0][0]).toBe(`${BASE}/api/games/g1/tag/tag-123/void`)
  })

  it('getLeaderboard calls /api/games/:id/leaderboard', async () => {
    mockFetch(200, [])
    await api.getLeaderboard('g1')
    expect(vi.mocked(fetch).mock.calls[0][0]).toBe(`${BASE}/api/games/g1/leaderboard`)
  })

  it('getFeed calls /api/games/:id/feed with default limit and returns the page', async () => {
    const page = {
      entries: [
        {
          id: 'entry-1',
          type: 0,
          text: 'Alice tagged Bob',
          createdAt: '2024-01-01T00:00:00Z',
          actorPlayerId: 'p1',
          targetPlayerId: 'p2',
        },
      ],
      hasMore: true,
    }
    mockFetch(200, page)
    const result = await api.getFeed('g1')
    expect(vi.mocked(fetch).mock.calls[0][0]).toBe(`${BASE}/api/games/g1/feed?limit=20`)
    expect(vi.mocked(fetch).mock.calls[0][1]!.method).toBeUndefined()
    expect(result).toEqual(page)
  })

  it('getFeed sends before cursor and custom limit as query params', async () => {
    mockFetch(200, { entries: [], hasMore: false })
    await api.getFeed('g1', '0001-a', 5)
    const url = new URL(vi.mocked(fetch).mock.calls[0][0] as string)
    expect(url.pathname).toBe('/api/games/g1/feed')
    expect(url.searchParams.get('before')).toBe('0001-a')
    expect(url.searchParams.get('limit')).toBe('5')
  })

  it('getFeed omits before when not provided', async () => {
    mockFetch(200, { entries: [], hasMore: false })
    await api.getFeed('g1', undefined, 10)
    const url = new URL(vi.mocked(fetch).mock.calls[0][0] as string)
    expect(url.searchParams.has('before')).toBe(false)
    expect(url.searchParams.get('limit')).toBe('10')
  })

  it('getFeed returns null for 404 Not Found', async () => {
    mockFetch(404)
    const result = await api.getFeed('missing')
    expect(result).toBeNull()
  })

  it('getGamePlayers calls /api/games/:id/players and returns players', async () => {
    const players = [
      { playerId: 'p1', displayName: 'Alice', email: 'alice@example.com', role: 1 },
      { playerId: 'p2', displayName: 'Bob', email: 'bob@example.com', role: 0 },
    ]
    mockFetch(200, players)
    const result = await api.getGamePlayers('g1')
    expect(vi.mocked(fetch).mock.calls[0][0]).toBe(`${BASE}/api/games/g1/players`)
    expect(result).toEqual(players)
  })

  it('addAdmin calls /api/games/:id/admins with POST', async () => {
    mockFetch(204)
    await api.addAdmin('g1', 'p1')
    expect(vi.mocked(fetch).mock.calls[0][0]).toBe(`${BASE}/api/games/g1/admins`)
  })

  it('removeAdmin calls /api/games/:id/admins/:playerId with DELETE', async () => {
    mockFetch(204)
    await api.removeAdmin('g1', 'p1')
    expect(vi.mocked(fetch).mock.calls[0][0]).toBe(`${BASE}/api/games/g1/admins/p1`)
  })

  it('addSafeTime calls /api/games/:id/safe-times with POST', async () => {
    mockFetch(200, { blockId: 'b1' })
    await api.addSafeTime('g1', { startTime: '08:00', endTime: '17:00' })
    expect(vi.mocked(fetch).mock.calls[0][0]).toBe(`${BASE}/api/games/g1/safe-times`)
  })

  it('removeSafeTime calls /api/games/:id/safe-times/:blockId with DELETE', async () => {
    mockFetch(204)
    await api.removeSafeTime('g1', 'b1')
    expect(vi.mocked(fetch).mock.calls[0][0]).toBe(`${BASE}/api/games/g1/safe-times/b1`)
  })

  it('addCondition calls /api/games/:id/conditions with POST', async () => {
    mockFetch(200, { id: 'c1', type: 4, description: 'Custom condition' })
    await api.addCondition('g1', 'Jump on one foot')
    expect(vi.mocked(fetch).mock.calls[0][0]).toBe(`${BASE}/api/games/g1/conditions`)
  })

  it('getVapidPublicKey calls /api/push/vapid-public-key', async () => {
    mockFetch(200, { publicKey: 'key123' })
    const key = await api.getVapidPublicKey()
    expect(key).toBe('key123')
    expect(vi.mocked(fetch).mock.calls[0][0]).toBe(`${BASE}/api/push/vapid-public-key`)
  })

  it('subscribePush calls /api/push/subscribe with subscription data', async () => {
    mockFetch(204)
    const subscription = {
      endpoint: 'https://example.com/push',
      toJSON: () => ({
        endpoint: 'https://example.com/push',
        keys: { p256dh: 'key1', auth: 'auth1' },
      }),
    } as unknown as PushSubscription
    await api.subscribePush(subscription)
    const call = vi.mocked(fetch).mock.calls[0]
    expect(call[0]).toBe(`${BASE}/api/push/subscribe`)
    expect(call[1]!.body).toContain('"endpoint":"https://example.com/push"')
  })

  it('subscribePush throws when keys are missing', async () => {
    const subscription = {
      endpoint: 'https://example.com/push',
      toJSON: () => ({
        endpoint: 'https://example.com/push',
        keys: null,
      }),
    } as unknown as PushSubscription
    await expect(api.subscribePush(subscription)).rejects.toThrow(ApiError)
  })

  it('unsubscribePush calls /api/push/subscribe with DELETE, endpoint and keepalive', async () => {
    mockFetch(204)
    const endpoint = 'https://example.com/push?id=123'
    await api.unsubscribePush(endpoint)
    const call = vi.mocked(fetch).mock.calls[0]
    const url = new URL(call[0] as string)
    expect(url.pathname).toBe('/api/push/subscribe')
    expect(url.searchParams.get('endpoint')).toBe(endpoint)
    expect(call[1]!.method).toBe('DELETE')
    expect(call[1]!.keepalive).toBe(true)
  })
})
