<script setup lang="ts">
import { Gamepad2 } from '@lucide/vue'
import { computed, onMounted, ref, watch } from 'vue'
import { useRouter } from 'vue-router'

import { api } from '@/api/client'
import Modal from '@/components/Modal.vue'
import { usePushNotifications } from '@/composables/usePushNotifications'
import { useAuthStore } from '@/stores'
import { gameRoleLabel, tagStatusLabel } from '@/types'
import type { ConditionDto, DevAssignment, DevPlayer, DevTag, PlayerDto } from '@/types'

interface SeededPlayer {
  player: PlayerDto
  token: string
  role: number
}

const authStore = useAuthStore()
const router = useRouter()
const push = usePushNotifications()

const isDev = import.meta.env.DEV

const isExpanded = ref(false)
const isLoading = ref(false)
const error = ref<string | null>(null)
const showEndGameModal = ref(false)

const devEmail = ref('test@example.com')
const playerCount = ref(5)
const autoStart = ref(true)

const seededPlayers = ref<SeededPlayer[]>(
  (() => {
    try {
      const saved = localStorage.getItem('hakwadag_dev_seeded_players')
      return saved ? (JSON.parse(saved) as SeededPlayer[]) : []
    } catch {
      return []
    }
  })(),
)

const quickActionGameId = ref(
  (() => {
    try {
      return localStorage.getItem('hakwadag_dev_quick_game_id') || ''
    } catch {
      return ''
    }
  })(),
)

const seededGameName = ref(
  (() => {
    try {
      return localStorage.getItem('hakwadag_dev_seeded_game_name') || ''
    } catch {
      return ''
    }
  })(),
)

const activeModal = ref<'submit' | 'confirm' | 'deny' | null>(null)
const actionLoading = ref(false)
const actionError = ref<string | null>(null)
const actionSuccess = ref<string | null>(null)

const modalAssignments = ref<DevAssignment[]>([])
const modalTags = ref<DevTag[]>([])
const modalDataLoading = ref(false)

const submitAssignmentId = ref('')
const submitConditionId = ref('')
const resolveTagId = ref('')

const scenarioPlayers = ref<DevPlayer[]>([])
const scenarioPlayerId = ref('')
const scenarioScore = ref(0)
const backdatedHoursAgo = ref(5)
const gameEndHours = ref<number | ''>(1)
const gameStartHoursAgo = ref<number | ''>(12)

const currentPlayer = computed(() => authStore.player)
const hasGameId = computed(() => quickActionGameId.value.trim().length > 0)
const ACTIVE_ASSIGNMENT_STATUS = 0
const pendingTags = computed(() => modalTags.value.filter((t) => t.status === 0))
const activeAssignments = computed(() =>
  modalAssignments.value.filter((assignment) => assignment.status === ACTIVE_ASSIGNMENT_STATUS),
)
const backdatedAssignment = computed(
  () =>
    activeAssignments.value.find((assignment) => assignment.hunterId === currentPlayer.value?.id) ??
    null,
)
const selectedAssignment = computed(
  () =>
    activeAssignments.value.find((assignment) => assignment.id === submitAssignmentId.value) ??
    null,
)
const selectedConditions = computed(() => selectedAssignment.value?.conditions ?? [])

function assignmentStatusLabel(status: number): string {
  switch (status) {
    case 0:
      return 'Active'
    case 1:
      return 'Completed'
    case 2:
      return 'Voided'
    case 3:
      return 'Target left'
    case 4:
      return 'Abandoned'
    default:
      return `Status ${status}`
  }
}

function conditionLabel(condition: ConditionDto): string {
  return condition.description?.trim() || `Condition type ${condition.type}`
}

function saveSeededPlayers() {
  localStorage.setItem('hakwadag_dev_seeded_players', JSON.stringify(seededPlayers.value))
}

function saveQuickGameId() {
  localStorage.setItem('hakwadag_dev_quick_game_id', quickActionGameId.value)
}

function saveSeededGameName() {
  localStorage.setItem('hakwadag_dev_seeded_game_name', seededGameName.value)
}

async function refreshSeededPlayerRoles() {
  if (!quickActionGameId.value.trim() || seededPlayers.value.length === 0) return
  try {
    const players = await api.devGetGamePlayers(quickActionGameId.value)
    const roleMap = new Map(players.map((p) => [p.playerId, p.role]))
    let changed = false
    for (const seeded of seededPlayers.value) {
      const currentRole = roleMap.get(seeded.player.id)
      if (currentRole !== undefined && currentRole !== seeded.role) {
        seeded.role = currentRole
        changed = true
      }
    }
    if (changed) {
      saveSeededPlayers()
    }
  } catch {
    // ignore — roles stay at their last known value
  }
}

onMounted(() => {
  void refreshSeededPlayerRoles()
  void loadScenarioPlayers()
})

async function loadScenarioPlayers() {
  if (!quickActionGameId.value.trim()) {
    scenarioPlayers.value = []
    modalAssignments.value = []
    return
  }
  try {
    const [players, assignments] = await Promise.all([
      api.devGetGamePlayers(quickActionGameId.value),
      api.devGetGameAssignments(quickActionGameId.value),
    ])
    scenarioPlayers.value = Array.isArray(players) ? players : []
    modalAssignments.value = Array.isArray(assignments) ? assignments : []
  } catch {
    scenarioPlayers.value = []
    modalAssignments.value = []
  }
}

async function handleDevLogin() {
  isLoading.value = true
  error.value = null
  try {
    await authStore.devLogin(devEmail.value)
    await router.push('/')
  } catch (err) {
    error.value = err instanceof Error ? err.message : 'Dev login failed'
  } finally {
    isLoading.value = false
  }
}

async function handleSeedGame() {
  isLoading.value = true
  error.value = null
  try {
    const result = await api.seedGame(Number(playerCount.value), autoStart.value)
    seededPlayers.value = result.players
    saveSeededPlayers()
    quickActionGameId.value = result.game.id
    saveQuickGameId()
    seededGameName.value = result.game.name
    saveSeededGameName()
  } catch (err) {
    error.value = err instanceof Error ? err.message : 'Seed game failed'
  } finally {
    isLoading.value = false
  }
}

function switchPlayer(token: string, player: PlayerDto) {
  api.setToken(token)
  authStore.player = player
  location.reload()
}

async function logout() {
  await push.detachSubscription()
  authStore.logout()
  location.reload()
}

function clearSeededPlayers() {
  seededPlayers.value = []
  seededGameName.value = ''
  localStorage.removeItem('hakwadag_dev_seeded_players')
  localStorage.removeItem('hakwadag_dev_seeded_game_name')
}

function openDashboard() {
  void router.push('/dev/dashboard')
}

function clearActionStatus() {
  actionError.value = null
  actionSuccess.value = null
}

async function loadModalData() {
  if (!quickActionGameId.value.trim()) return
  modalDataLoading.value = true
  try {
    const [assignments, tags] = await Promise.all([
      api.devGetGameAssignments(quickActionGameId.value),
      api.devGetGameTags(quickActionGameId.value),
    ])
    modalAssignments.value = assignments
    modalTags.value = tags
  } catch (err) {
    actionError.value = err instanceof Error ? err.message : 'Failed to load game data'
  } finally {
    modalDataLoading.value = false
  }
}

function openModal(type: 'submit' | 'confirm' | 'deny') {
  activeModal.value = type
  clearActionStatus()
  submitAssignmentId.value = ''
  submitConditionId.value = ''
  resolveTagId.value = ''
  void loadModalData()
}

function closeModal() {
  activeModal.value = null
  clearActionStatus()
}

async function handleSubmitTag() {
  const assignment = selectedAssignment.value
  if (!quickActionGameId.value || !assignment || !submitConditionId.value) {
    actionError.value = 'Please select an assignment and a condition'
    return
  }
  actionLoading.value = true
  clearActionStatus()
  try {
    await api.devSubmitTag(
      quickActionGameId.value,
      assignment.hunterId,
      assignment.id,
      submitConditionId.value,
    )
    actionSuccess.value = 'Tag submitted'
    void loadModalData()
  } catch (err) {
    actionError.value = err instanceof Error ? err.message : 'Submit tag failed'
  } finally {
    actionLoading.value = false
  }
}

async function handleConfirmTag() {
  if (!resolveTagId.value) {
    actionError.value = 'Please select a pending tag'
    return
  }
  actionLoading.value = true
  clearActionStatus()
  try {
    await api.devConfirmTag(resolveTagId.value)
    actionSuccess.value = 'Tag confirmed'
    void loadModalData()
  } catch (err) {
    actionError.value = err instanceof Error ? err.message : 'Confirm tag failed'
  } finally {
    actionLoading.value = false
  }
}

async function handleDenyTag() {
  if (!resolveTagId.value) {
    actionError.value = 'Please select a pending tag'
    return
  }
  actionLoading.value = true
  clearActionStatus()
  try {
    await api.devDenyTag(resolveTagId.value)
    actionSuccess.value = 'Tag denied'
    void loadModalData()
  } catch (err) {
    actionError.value = err instanceof Error ? err.message : 'Deny tag failed'
  } finally {
    actionLoading.value = false
  }
}

function handleEndGame() {
  if (!quickActionGameId.value) {
    actionError.value = 'No game selected'
    return
  }
  showEndGameModal.value = true
}

async function confirmEndGame() {
  showEndGameModal.value = false
  actionLoading.value = true
  clearActionStatus()
  try {
    await api.devEndGame(quickActionGameId.value)
    actionSuccess.value = 'Game ended'
  } catch (err) {
    actionError.value = err instanceof Error ? err.message : 'End game failed'
  } finally {
    actionLoading.value = false
  }
}

async function handleSeedFeed() {
  if (!quickActionGameId.value.trim()) {
    actionError.value = 'No game selected'
    return
  }
  actionLoading.value = true
  clearActionStatus()
  try {
    const result = await api.devSeedFeed(quickActionGameId.value, 50)
    actionSuccess.value = `Seeded ${result.seededCount} feed entries`
  } catch (err) {
    actionError.value = err instanceof Error ? err.message : 'Seed feed failed'
  } finally {
    actionLoading.value = false
  }
}

async function handleSetScore() {
  if (!quickActionGameId.value.trim() || !scenarioPlayerId.value) {
    actionError.value = 'Select a player first'
    return
  }
  const score = Number(scenarioScore.value)
  if (!Number.isFinite(score) || score < 0) {
    actionError.value = 'Score must be zero or greater'
    return
  }
  actionLoading.value = true
  clearActionStatus()
  try {
    const result = await api.devSetPlayerScore(
      quickActionGameId.value,
      scenarioPlayerId.value,
      score,
    )
    actionSuccess.value = `Score set to ${result?.score ?? score}`
    void loadScenarioPlayers()
  } catch (err) {
    actionError.value = err instanceof Error ? err.message : 'Set score failed'
  } finally {
    actionLoading.value = false
  }
}

async function handleBackdatedTag() {
  const hunter = currentPlayer.value
  const assignment = backdatedAssignment.value
  if (!quickActionGameId.value.trim() || !hunter || !assignment) {
    actionError.value = 'You have no active assignment — force one first'
    return
  }
  const hoursAgo = Number(backdatedHoursAgo.value)
  if (!Number.isFinite(hoursAgo) || hoursAgo < 0) {
    actionError.value = 'Hours ago must be zero or greater'
    return
  }
  const now = Date.now()
  const submittedMs = now - hoursAgo * 60 * 60 * 1000
  const resolvedMs = Math.min(now, submittedMs + 60 * 1000)
  actionLoading.value = true
  clearActionStatus()
  try {
    await api.devBackdatedTag(quickActionGameId.value, {
      hunterId: hunter.id,
      targetId: assignment.targetId,
      submittedAt: new Date(submittedMs).toISOString(),
      resolvedAt: new Date(resolvedMs).toISOString(),
    })
    actionSuccess.value = 'Backdated tag confirmed'
    void loadScenarioPlayers()
  } catch (err) {
    actionError.value = err instanceof Error ? err.message : 'Backdated tag failed'
  } finally {
    actionLoading.value = false
  }
}

async function handleSetGameStart() {
  if (!quickActionGameId.value.trim()) {
    actionError.value = 'No game selected'
    return
  }
  const hoursAgo = Number(gameStartHoursAgo.value)
  if (!Number.isFinite(hoursAgo) || hoursAgo < 0) {
    actionError.value = 'Hours ago must be zero or greater'
    return
  }
  actionLoading.value = true
  clearActionStatus()
  try {
    await api.devSetGameStart(quickActionGameId.value, hoursAgo)
    actionSuccess.value = 'Game start time updated'
  } catch (err) {
    actionError.value = err instanceof Error ? err.message : 'Set game start failed'
  } finally {
    actionLoading.value = false
  }
}

async function handleSetGameEnd() {
  if (!quickActionGameId.value.trim()) {
    actionError.value = 'No game selected'
    return
  }
  let endsAt: string | null
  if (gameEndHours.value === '') {
    endsAt = null
  } else {
    const hours = Number(gameEndHours.value)
    if (!Number.isFinite(hours)) {
      actionError.value = 'Hours from now must be a number'
      return
    }
    endsAt = new Date(Date.now() + hours * 60 * 60 * 1000).toISOString()
  }
  actionLoading.value = true
  clearActionStatus()
  try {
    await api.devSetScheduledEnd(quickActionGameId.value, endsAt)
    actionSuccess.value = endsAt ? 'Game end time updated' : 'Game end time cleared'
  } catch (err) {
    actionError.value = err instanceof Error ? err.message : 'Set game end failed'
  } finally {
    actionLoading.value = false
  }
}

async function handleForceAssignment() {
  if (!quickActionGameId.value.trim() || !scenarioPlayerId.value) {
    actionError.value = 'Select a player first'
    return
  }
  actionLoading.value = true
  clearActionStatus()
  try {
    const result = await api.devForceAssignment(quickActionGameId.value, scenarioPlayerId.value)
    const taggers = result?.grudgeOffer?.candidates.map((candidate) => candidate.displayName) ?? []
    actionSuccess.value = result?.grudgeOffer
      ? `Revenge offer pending for ${taggers.join(', ')}`
      : 'Assignment forced'
    void loadScenarioPlayers()
  } catch (err) {
    actionError.value = err instanceof Error ? err.message : 'Force assignment failed'
  } finally {
    actionLoading.value = false
  }
}

watch(activeModal, (modal) => {
  if (modal) {
    void loadModalData()
  }
})

watch(submitAssignmentId, () => {
  submitConditionId.value = ''
})

watch(quickActionGameId, () => {
  saveQuickGameId()
  void loadScenarioPlayers()
})

watch(isExpanded, (expanded) => {
  if (expanded) {
    void refreshSeededPlayerRoles()
    void loadScenarioPlayers()
  }
})
</script>

<template>
  <div v-if="isDev" class="dev-switcher" :class="{ 'dev-switcher--expanded': isExpanded }">
    <button
      type="button"
      class="dev-switcher__toggle"
      :aria-label="isExpanded ? 'Close dev player switcher' : 'Open dev player switcher'"
      @click="isExpanded = !isExpanded"
    >
      <Gamepad2 class="dev-switcher__icon" :size="20" />
      <span v-if="isExpanded" class="dev-switcher__title">Dev</span>
    </button>

    <div
      v-if="isExpanded"
      class="dev-switcher__panel"
      role="dialog"
      aria-label="Dev player switcher"
    >
      <div class="dev-switcher__panel-header">
        <span class="dev-switcher__panel-title">Dev Tools</span>
        <button
          type="button"
          class="dev-switcher__panel-close"
          aria-label="Close dev panel"
          @click="isExpanded = false"
        >
          ×
        </button>
      </div>

      <div class="dev-switcher__section">
        <p class="dev-switcher__label">Current player</p>
        <div v-if="currentPlayer" class="dev-switcher__current-player">
          <div class="dev-switcher__current-player-info">
            <p class="dev-switcher__name">
              {{ currentPlayer.displayName }}
            </p>
            <p class="dev-switcher__email">
              {{ currentPlayer.email }}
            </p>
          </div>
          <button
            type="button"
            class="dev-switcher__button dev-switcher__button--logout"
            @click="logout"
          >
            Logout
          </button>
        </div>
        <p v-else class="dev-switcher__muted">Not logged in</p>
      </div>

      <div class="dev-switcher__section">
        <p class="dev-switcher__label">Dashboard</p>
        <button
          id="dev-open-dashboard"
          type="button"
          class="dev-switcher__button dev-switcher__button--secondary"
          @click="openDashboard"
        >
          Open Dashboard
        </button>
      </div>

      <div class="dev-switcher__section">
        <label class="dev-switcher__label" for="dev-email">Dev login</label>
        <input
          id="dev-email"
          v-model="devEmail"
          type="email"
          class="dev-switcher__input"
          placeholder="test@example.com"
          @keydown.enter="handleDevLogin"
        />
        <button
          id="dev-login-button"
          type="button"
          class="dev-switcher__button"
          :disabled="isLoading"
          @click="handleDevLogin"
        >
          {{ isLoading ? 'Logging in...' : 'Dev Login' }}
        </button>
      </div>

      <div class="dev-switcher__section">
        <label class="dev-switcher__label" for="dev-player-count">Seed game</label>
        <input
          id="dev-player-count"
          v-model="playerCount"
          type="number"
          min="2"
          max="20"
          class="dev-switcher__input"
          @keydown.enter="handleSeedGame"
        />
        <label class="dev-switcher__checkbox-label">
          <input v-model="autoStart" type="checkbox" class="dev-switcher__checkbox" />
          Auto-start
        </label>
        <button
          id="dev-seed-game-button"
          type="button"
          class="dev-switcher__button"
          :disabled="isLoading"
          @click="handleSeedGame"
        >
          {{ isLoading ? 'Seeding...' : 'Seed Game' }}
        </button>
      </div>

      <div v-if="seededPlayers.length" class="dev-switcher__section">
        <div class="dev-switcher__row">
          <p class="dev-switcher__label">Seeded players</p>
          <button type="button" class="dev-switcher__text-button" @click="clearSeededPlayers">
            Clear
          </button>
        </div>
        <p v-if="seededGameName" class="dev-switcher__game-name">
          {{ seededGameName }}
        </p>
        <ul class="dev-switcher__list">
          <li
            v-for="{ player, token, role } in seededPlayers"
            :key="player.id"
            class="dev-switcher__player"
          >
            <span class="dev-switcher__player-info">
              <span class="dev-switcher__player-name">
                {{ player.displayName }}
                <span class="dev-switcher__player-role">{{ gameRoleLabel(role) }}</span>
              </span>
              <span class="dev-switcher__player-email">{{ player.email }}</span>
            </span>
            <button
              type="button"
              class="dev-switcher__switch-button"
              @click="switchPlayer(token, player)"
            >
              Switch
            </button>
          </li>
        </ul>
      </div>

      <div class="dev-switcher__section">
        <p class="dev-switcher__label">Quick Actions</p>
        <label class="dev-switcher__label dev-switcher__label--small" for="dev-quick-game-id"
          >Current game ID</label
        >
        <input
          id="dev-quick-game-id"
          v-model="quickActionGameId"
          type="text"
          class="dev-switcher__input"
          placeholder="Paste game ID here"
        />
        <div class="dev-switcher__quick-actions">
          <button
            type="button"
            class="dev-switcher__quick-button"
            :disabled="!hasGameId || actionLoading"
            @click="openModal('submit')"
          >
            Submit Tag
          </button>
          <button
            type="button"
            class="dev-switcher__quick-button"
            :disabled="!hasGameId || actionLoading"
            @click="openModal('confirm')"
          >
            Confirm Tag
          </button>
          <button
            type="button"
            class="dev-switcher__quick-button"
            :disabled="!hasGameId || actionLoading"
            @click="openModal('deny')"
          >
            Deny Tag
          </button>
          <button
            type="button"
            class="dev-switcher__quick-button dev-switcher__quick-button--danger"
            :disabled="!hasGameId || actionLoading"
            @click="handleEndGame"
          >
            End Game
          </button>
        </div>
        <button
          id="dev-seed-feed-button"
          type="button"
          class="dev-switcher__button dev-switcher__button--secondary dev-switcher__seed-feed-button"
          :disabled="!hasGameId || actionLoading"
          @click="handleSeedFeed"
        >
          Seed 50 feed entries
        </button>
        <p v-if="actionError" class="dev-switcher__error" role="alert">
          {{ actionError }}
        </p>
        <p v-if="actionSuccess" class="dev-switcher__success" role="status">
          {{ actionSuccess }}
        </p>
      </div>

      <div class="dev-switcher__section">
        <p class="dev-switcher__label">Test mechanics</p>

        <div
          class="dev-switcher__group"
          role="group"
          aria-labelledby="dev-group-player-actions-title"
        >
          <p id="dev-group-player-actions-title" class="dev-switcher__group-title">
            Player actions
          </p>
          <label class="dev-switcher__label dev-switcher__label--small" for="dev-scenario-player">
            Player
          </label>
          <select
            id="dev-scenario-player"
            v-model="scenarioPlayerId"
            class="dev-switcher__input"
            :disabled="!hasGameId"
          >
            <option value="">Select a player</option>
            <option
              v-for="player in scenarioPlayers"
              :key="player.playerId"
              :value="player.playerId"
            >
              {{ player.displayName }} ({{ player.score }} pts)
            </option>
          </select>
          <div class="dev-switcher__scenario-row">
            <label class="dev-switcher__label dev-switcher__label--small" for="dev-scenario-score">
              New score
            </label>
            <input
              id="dev-scenario-score"
              v-model.number="scenarioScore"
              type="number"
              min="0"
              class="dev-switcher__input dev-switcher__input--compact"
            />
            <button
              id="dev-set-score-button"
              type="button"
              class="dev-switcher__scenario-button"
              :disabled="!hasGameId || actionLoading"
              @click="handleSetScore"
            >
              Set score
            </button>
          </div>
          <div class="dev-switcher__scenario-row">
            <p class="dev-switcher__label dev-switcher__label--small">Force assignment</p>
            <button
              id="dev-force-assignment-button"
              type="button"
              class="dev-switcher__scenario-button dev-switcher__scenario-button--secondary"
              :disabled="!hasGameId || actionLoading"
              @click="handleForceAssignment"
            >
              Force assignment
            </button>
          </div>
        </div>

        <div class="dev-switcher__group" role="group" aria-labelledby="dev-group-backdated-title">
          <p id="dev-group-backdated-title" class="dev-switcher__group-title">Backdated tag</p>
          <p class="dev-switcher__label dev-switcher__label--small">
            Hunter: {{ currentPlayer?.displayName ?? 'not logged in' }}
          </p>
          <p
            v-if="backdatedAssignment"
            id="dev-backdated-target"
            class="dev-switcher__label dev-switcher__label--small"
          >
            Target (from your assignment): {{ backdatedAssignment.targetName }}
          </p>
          <p v-else id="dev-backdated-no-assignment" class="dev-switcher__muted">
            You have no active assignment — force one first
          </p>
          <label class="dev-switcher__label dev-switcher__label--small" for="dev-backdated-hours">
            Tagged this many hours ago
          </label>
          <div class="dev-switcher__scenario-row">
            <input
              id="dev-backdated-hours"
              v-model.number="backdatedHoursAgo"
              type="number"
              min="0"
              step="0.5"
              class="dev-switcher__input dev-switcher__input--compact"
            />
            <button
              id="dev-backdated-tag-button"
              type="button"
              class="dev-switcher__scenario-button"
              :disabled="!hasGameId || actionLoading || !backdatedAssignment"
              @click="handleBackdatedTag"
            >
              Backdated tag
            </button>
          </div>
        </div>

        <div class="dev-switcher__group" role="group" aria-labelledby="dev-group-game-timing-title">
          <p id="dev-group-game-timing-title" class="dev-switcher__group-title">Game timing</p>
          <label class="dev-switcher__label dev-switcher__label--small" for="dev-start-hours-ago">
            Start time — hours ago
          </label>
          <div class="dev-switcher__scenario-row">
            <input
              id="dev-start-hours-ago"
              v-model.number="gameStartHoursAgo"
              type="number"
              min="0"
              step="0.5"
              class="dev-switcher__input dev-switcher__input--compact"
            />
            <button
              id="dev-set-game-start-button"
              type="button"
              class="dev-switcher__scenario-button dev-switcher__scenario-button--secondary"
              :disabled="!hasGameId || actionLoading"
              @click="handleSetGameStart"
            >
              Set game start
            </button>
          </div>
          <p class="dev-switcher__label dev-switcher__label--small">End time — hours from now</p>
          <div class="dev-switcher__scenario-row">
            <input
              id="dev-end-hours"
              v-model.number="gameEndHours"
              type="number"
              step="0.5"
              class="dev-switcher__input dev-switcher__input--compact"
              aria-label="Hours from now"
            />
            <button
              id="dev-set-game-end-button"
              type="button"
              class="dev-switcher__scenario-button dev-switcher__scenario-button--secondary"
              :disabled="!hasGameId || actionLoading"
              @click="handleSetGameEnd"
            >
              Set game end
            </button>
          </div>
        </div>
      </div>

      <p v-if="error" class="dev-switcher__error" role="alert">
        {{ error }}
      </p>
    </div>

    <Teleport to="body">
      <div v-if="isExpanded" class="dev-switcher__backdrop" @click="isExpanded = false" />
    </Teleport>

    <Teleport to="body">
      <Transition name="dev-modal">
        <div v-if="activeModal" class="dev-switcher__modal-backdrop" @click="closeModal">
          <div class="dev-switcher__modal" role="dialog" aria-modal="true" @click.stop>
            <header class="dev-switcher__modal-header">
              <h3 class="dev-switcher__modal-title">
                {{
                  activeModal === 'submit'
                    ? 'Submit Tag'
                    : activeModal === 'confirm'
                      ? 'Confirm Tag'
                      : 'Deny Tag'
                }}
              </h3>
              <button
                type="button"
                class="dev-switcher__modal-close"
                aria-label="Close"
                @click="closeModal"
              >
                ×
              </button>
            </header>

            <div class="dev-switcher__modal-body">
              <p v-if="modalDataLoading" class="dev-switcher__modal-loading">Loading...</p>

              <template v-if="!modalDataLoading">
                <div v-if="activeModal === 'submit'" class="dev-switcher__modal-form">
                  <label class="dev-switcher__modal-label" for="dev-submit-assignment"
                    >Assignment</label
                  >
                  <select
                    id="dev-submit-assignment"
                    v-model="submitAssignmentId"
                    class="dev-switcher__input"
                  >
                    <option value="">Select an assignment</option>
                    <option
                      v-for="assignment in activeAssignments"
                      :key="assignment.id"
                      :value="assignment.id"
                    >
                      {{ assignment.hunterName }} → {{ assignment.targetName }} ({{
                        assignmentStatusLabel(assignment.status)
                      }})
                    </option>
                  </select>
                  <p v-if="!activeAssignments.length" class="dev-switcher__modal-hint">
                    No active assignments available.
                  </p>

                  <label class="dev-switcher__modal-label" for="dev-submit-condition"
                    >Condition</label
                  >
                  <select
                    id="dev-submit-condition"
                    v-model="submitConditionId"
                    class="dev-switcher__input"
                    :disabled="!selectedAssignment"
                  >
                    <option value="">Select a condition</option>
                    <option
                      v-for="condition in selectedConditions"
                      :key="condition.id"
                      :value="condition.id"
                    >
                      {{ conditionLabel(condition) }}
                    </option>
                  </select>
                  <p
                    v-if="selectedAssignment && !selectedConditions.length"
                    class="dev-switcher__modal-hint"
                  >
                    This assignment has no conditions.
                  </p>
                </div>

                <div
                  v-if="activeModal === 'confirm' || activeModal === 'deny'"
                  class="dev-switcher__modal-form"
                >
                  <label class="dev-switcher__modal-label" for="dev-resolve-tag">Pending tag</label>
                  <select id="dev-resolve-tag" v-model="resolveTagId" class="dev-switcher__input">
                    <option value="">Select a pending tag</option>
                    <option v-for="tag in pendingTags" :key="tag.id" :value="tag.id">
                      {{ tag.hunterName }} → {{ tag.targetName }} ({{ tagStatusLabel(tag.status) }})
                    </option>
                  </select>
                  <p v-if="!pendingTags.length" class="dev-switcher__modal-hint">
                    No pending tags available.
                  </p>
                </div>

                <p v-if="actionError" class="dev-switcher__modal-error" role="alert">
                  {{ actionError }}
                </p>
                <p v-if="actionSuccess" class="dev-switcher__modal-success" role="status">
                  {{ actionSuccess }}
                </p>
              </template>
            </div>

            <footer class="dev-switcher__modal-footer">
              <button
                type="button"
                class="dev-switcher__modal-button dev-switcher__modal-button--secondary"
                @click="closeModal"
              >
                Cancel
              </button>
              <button
                v-if="activeModal === 'submit'"
                type="button"
                class="dev-switcher__modal-button"
                :disabled="actionLoading || modalDataLoading"
                @click="handleSubmitTag"
              >
                {{ actionLoading ? 'Submitting...' : 'Submit' }}
              </button>
              <button
                v-if="activeModal === 'confirm'"
                type="button"
                class="dev-switcher__modal-button"
                :disabled="actionLoading || modalDataLoading || !resolveTagId"
                @click="handleConfirmTag"
              >
                {{ actionLoading ? 'Confirming...' : 'Confirm' }}
              </button>
              <button
                v-if="activeModal === 'deny'"
                type="button"
                class="dev-switcher__modal-button dev-switcher__modal-button--danger"
                :disabled="actionLoading || modalDataLoading || !resolveTagId"
                @click="handleDenyTag"
              >
                {{ actionLoading ? 'Denying...' : 'Deny' }}
              </button>
            </footer>
          </div>
        </div>
      </Transition>
    </Teleport>

    <Modal :open="showEndGameModal" title="End game" @close="showEndGameModal = false">
      <p>End the current game? This cannot be undone.</p>
      <template #footer>
        <button
          type="button"
          class="dev-switcher__modal-button dev-switcher__modal-button--secondary"
          @click="showEndGameModal = false"
        >
          Cancel
        </button>
        <button
          type="button"
          class="dev-switcher__modal-button dev-switcher__modal-button--danger"
          :disabled="actionLoading"
          @click="confirmEndGame"
        >
          Confirm
        </button>
      </template>
    </Modal>
  </div>
</template>

<style scoped>
.dev-switcher,
.dev-switcher__modal-backdrop {
  --dev-bg: rgba(15, 23, 42, 0.92);
  --dev-border: rgba(148, 163, 184, 0.2);
  --dev-text: #f8fafc;
  --dev-muted: #94a3b8;
  --dev-accent: #f59e0b;
  --dev-accent-hover: #d97706;
  --dev-danger: #f87171;
  --dev-radius: 0.875rem;
}

.dev-switcher {
  bottom: 1rem;
  color: var(--dev-text);
  font-family: 'DM Sans', ui-sans-serif, system-ui, sans-serif;
  position: fixed;
  right: 1rem;
  z-index: 100;
}

[data-theme='dark'] .dev-switcher,
[data-theme='dark'] .dev-switcher__modal-backdrop {
  --dev-bg: rgba(30, 41, 59, 0.95);
  --dev-border: rgba(245, 158, 11, 0.3);
  --dev-text: #f1f5f9;
  --dev-muted: #cbd5e1;
}

.dev-switcher__toggle {
  align-items: center;
  background: var(--dev-bg);
  backdrop-filter: blur(8px);
  border: 1px solid var(--dev-border);
  border-radius: var(--dev-radius);
  box-shadow: 0 8px 24px rgba(0, 0, 0, 0.25);
  color: var(--dev-text);
  cursor: pointer;
  display: inline-flex;
  font-size: 0.875rem;
  font-weight: 700;
  gap: 0.5rem;
  min-height: 2.75rem;
  padding: 0.5rem 0.75rem;
  transition:
    background-color 0.15s ease,
    transform 0.15s ease;
  -webkit-tap-highlight-color: transparent;
}

.dev-switcher__toggle:hover {
  background: rgba(15, 23, 42, 0.98);
}

.dev-switcher__toggle:active {
  transform: scale(0.96);
}

.dev-switcher__icon {
  color: currentColor;
  flex-shrink: 0;
}

.dev-switcher__panel {
  background: var(--dev-bg);
  backdrop-filter: blur(8px);
  border: 1px solid var(--dev-border);
  border-radius: var(--dev-radius);
  box-shadow: 0 20px 40px rgba(0, 0, 0, 0.35);
  margin-top: 0.75rem;
  max-height: 70vh;
  max-width: 22rem;
  min-width: 18rem;
  overflow-y: auto;
  padding: 1rem;
  width: calc(100vw - 2rem);
}

.dev-switcher__panel-header {
  align-items: center;
  display: flex;
  justify-content: space-between;
  margin-bottom: 1rem;
  padding-bottom: 0.75rem;
  border-bottom: 1px solid var(--dev-border);
}

.dev-switcher__panel-title {
  color: var(--dev-accent);
  font-size: 0.875rem;
  font-weight: 700;
  letter-spacing: 0.05em;
  text-transform: uppercase;
}

.dev-switcher__panel-close {
  align-items: center;
  background: transparent;
  border: 0;
  border-radius: 0.5rem;
  color: var(--dev-muted);
  cursor: pointer;
  display: flex;
  font-size: 1.5rem;
  height: 2rem;
  justify-content: center;
  padding: 0;
  width: 2rem;
  transition:
    background-color 0.15s ease,
    color 0.15s ease;
}

.dev-switcher__panel-close:hover {
  background: rgba(30, 41, 59, 0.8);
  color: var(--dev-text);
}

.dev-switcher__section + .dev-switcher__section {
  border-top: 1px solid var(--dev-border);
  margin-top: 1rem;
  padding-top: 1rem;
}

.dev-switcher__row {
  align-items: center;
  display: flex;
  justify-content: space-between;
  gap: 0.75rem;
}

.dev-switcher__label {
  color: var(--dev-accent);
  display: block;
  font-size: 0.75rem;
  font-weight: 700;
  letter-spacing: 0.05em;
  margin: 0 0 0.5rem;
  text-transform: uppercase;
}

.dev-switcher__name {
  font-size: 1rem;
  font-weight: 700;
  margin: 0;
}

.dev-switcher__email,
.dev-switcher__muted,
.dev-switcher__player-email {
  color: var(--dev-muted);
  font-size: 0.8125rem;
  margin: 0.125rem 0 0;
}

.dev-switcher__input {
  background: rgba(30, 41, 59, 0.8);
  border: 1px solid var(--dev-border);
  border-radius: 0.625rem;
  color: var(--dev-text);
  font: inherit;
  font-size: 0.875rem;
  margin-bottom: 0.5rem;
  min-height: 2.25rem;
  padding: 0.5rem 0.75rem;
  width: 100%;
}

.dev-switcher__input:focus {
  border-color: var(--dev-accent);
  box-shadow: 0 0 0 2px rgba(245, 158, 11, 0.25);
  outline: none;
}

.dev-switcher__checkbox-label {
  align-items: center;
  color: var(--dev-text);
  cursor: pointer;
  display: flex;
  font-size: 0.875rem;
  gap: 0.5rem;
  margin-bottom: 0.5rem;
}

.dev-switcher__checkbox {
  accent-color: var(--dev-accent);
  cursor: pointer;
  height: 1rem;
  width: 1rem;
}

.dev-switcher__button {
  background: var(--dev-accent);
  border: 0;
  border-radius: 0.625rem;
  color: #0f172a;
  cursor: pointer;
  font: inherit;
  font-size: 0.875rem;
  font-weight: 700;
  min-height: 2.25rem;
  padding: 0.5rem 0.75rem;
  transition: background-color 0.15s ease;
  width: 100%;
}

.dev-switcher__button:hover:not(:disabled) {
  background: var(--dev-accent-hover);
}

.dev-switcher__button:disabled {
  cursor: not-allowed;
  opacity: 0.6;
}

.dev-switcher__text-button {
  background: transparent;
  border: 0;
  color: var(--dev-muted);
  cursor: pointer;
  font: inherit;
  font-size: 0.75rem;
  padding: 0;
}

.dev-switcher__text-button:hover {
  color: var(--dev-text);
}

.dev-switcher__game-name {
  color: var(--dev-text);
  font-size: 0.8125rem;
  font-weight: 600;
  margin: 0 0 0.5rem;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.dev-switcher__list {
  display: grid;
  gap: 0.5rem;
  list-style: none;
  margin: 0;
  padding: 0;
}

.dev-switcher__player {
  align-items: center;
  background: rgba(30, 41, 59, 0.6);
  border-radius: 0.625rem;
  display: flex;
  gap: 0.75rem;
  justify-content: space-between;
  padding: 0.5rem 0.5rem 0.5rem 0.75rem;
}

.dev-switcher__player-info {
  display: grid;
  gap: 0.125rem;
  min-width: 0;
}

.dev-switcher__player-name {
  font-size: 0.875rem;
  font-weight: 600;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.dev-switcher__player-role {
  background: rgba(245, 158, 11, 0.2);
  border-radius: 0.25rem;
  color: var(--dev-accent);
  font-size: 0.6875rem;
  font-weight: 700;
  margin-left: 0.375rem;
  padding: 0.125rem 0.375rem;
  text-transform: uppercase;
  vertical-align: middle;
}

.dev-switcher__player-email {
  margin: 0;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.dev-switcher__switch-button {
  background: rgba(245, 158, 11, 0.15);
  border: 1px solid rgba(245, 158, 11, 0.3);
  border-radius: 0.5rem;
  color: var(--dev-accent);
  cursor: pointer;
  flex-shrink: 0;
  font: inherit;
  font-size: 0.75rem;
  font-weight: 700;
  min-height: 2rem;
  padding: 0 0.625rem;
  transition: background-color 0.15s ease;
}

.dev-switcher__switch-button:hover {
  background: rgba(245, 158, 11, 0.25);
}

.dev-switcher__error {
  color: var(--dev-danger);
  font-size: 0.8125rem;
  margin: 1rem 0 0;
}

.dev-switcher__success {
  color: #86efac;
  font-size: 0.8125rem;
  margin: 0.75rem 0 0;
}

.dev-switcher__button--secondary {
  background: rgba(30, 41, 59, 0.8);
  border: 1px solid var(--dev-border);
  color: var(--dev-text);
}

.dev-switcher__button--secondary:hover:not(:disabled) {
  background: rgba(51, 65, 85, 0.9);
}

.dev-switcher__button--logout {
  background: rgba(248, 113, 113, 0.15);
  border: 1px solid rgba(248, 113, 113, 0.3);
  color: var(--dev-danger);
  flex-shrink: 0;
  width: auto;
}

.dev-switcher__button--logout:hover:not(:disabled) {
  background: rgba(248, 113, 113, 0.25);
}

.dev-switcher__current-player {
  align-items: center;
  display: flex;
  gap: 0.75rem;
  justify-content: space-between;
}

.dev-switcher__current-player-info {
  min-width: 0;
}

.dev-switcher__label--small {
  color: var(--dev-muted);
  font-size: 0.6875rem;
  text-transform: none;
}

.dev-switcher__quick-actions {
  display: grid;
  gap: 0.5rem;
  grid-template-columns: repeat(2, 1fr);
}

.dev-switcher__quick-button {
  background: rgba(30, 41, 59, 0.8);
  border: 1px solid var(--dev-border);
  border-radius: 0.625rem;
  color: var(--dev-text);
  cursor: pointer;
  font: inherit;
  font-size: 0.8125rem;
  font-weight: 600;
  min-height: 2.25rem;
  padding: 0.5rem;
  transition: background-color 0.15s ease;
}

.dev-switcher__quick-button:hover:not(:disabled) {
  background: rgba(51, 65, 85, 0.9);
}

.dev-switcher__quick-button:disabled {
  cursor: not-allowed;
  opacity: 0.5;
}

.dev-switcher__quick-button--danger {
  border-color: rgba(248, 113, 113, 0.4);
  color: var(--dev-danger);
}

.dev-switcher__quick-button--danger:hover:not(:disabled) {
  background: rgba(248, 113, 113, 0.15);
}

.dev-switcher__seed-feed-button {
  margin-top: 0.5rem;
}

.dev-switcher__group {
  background: var(--dev-bg);
  border: 1px solid var(--dev-border);
  border-radius: 0.625rem;
  padding: 0.625rem 0.75rem;
}

.dev-switcher__group + .dev-switcher__group {
  margin-top: 0.5rem;
}

.dev-switcher__group-title {
  color: var(--dev-text);
  font-size: 0.75rem;
  font-weight: 700;
  letter-spacing: 0.04em;
  margin: 0 0 0.5rem;
  text-transform: uppercase;
}

.dev-switcher__group .dev-switcher__label--small {
  margin-bottom: 0.25rem;
}

.dev-switcher__group > :last-child {
  margin-bottom: 0;
}

.dev-switcher__scenario-row {
  display: flex;
  gap: 0.5rem;
  margin-bottom: 0.5rem;
}

.dev-switcher__scenario-row .dev-switcher__input {
  flex: 1;
  margin-bottom: 0;
  min-width: 0;
}

.dev-switcher__scenario-row .dev-switcher__label {
  align-self: center;
  flex-shrink: 0;
  margin-bottom: 0;
  white-space: nowrap;
}

.dev-switcher__input--compact {
  margin-bottom: 0.5rem;
}

.dev-switcher__scenario-button {
  background: var(--dev-accent);
  border: 0;
  border-radius: 0.625rem;
  color: #0f172a;
  cursor: pointer;
  flex-shrink: 0;
  font: inherit;
  font-size: 0.8125rem;
  font-weight: 700;
  min-height: 2.25rem;
  padding: 0.5rem 0.75rem;
  transition: background-color 0.15s ease;
  width: 100%;
}

.dev-switcher__scenario-row .dev-switcher__scenario-button,
.dev-switcher__scenario-button--secondary {
  width: auto;
}

.dev-switcher__scenario-row .dev-switcher__scenario-button {
  margin-bottom: 0;
}

.dev-switcher__group .dev-switcher__scenario-row:last-child {
  margin-bottom: 0;
}

.dev-switcher__scenario-button:hover:not(:disabled) {
  background: var(--dev-accent-hover);
}

.dev-switcher__scenario-button:disabled {
  cursor: not-allowed;
  opacity: 0.5;
}

.dev-switcher__scenario-button--secondary {
  background: rgba(30, 41, 59, 0.8);
  border: 1px solid var(--dev-border);
  color: var(--dev-text);
  margin-bottom: 0.5rem;
  width: 100%;
}

.dev-switcher__scenario-button--secondary:hover:not(:disabled) {
  background: rgba(51, 65, 85, 0.9);
}

.dev-switcher__backdrop {
  inset: 0;
  position: fixed;
  z-index: 99;
}

.dev-switcher__modal-backdrop {
  align-items: center;
  background: rgba(15, 23, 42, 0.75);
  backdrop-filter: blur(2px);
  display: flex;
  inset: 0;
  justify-content: center;
  padding: 1rem;
  position: fixed;
  z-index: 200;
}

.dev-switcher__modal {
  background: var(--dev-bg);
  border: 1px solid var(--dev-border);
  border-radius: var(--dev-radius);
  box-shadow: 0 20px 40px rgba(0, 0, 0, 0.4);
  max-height: 80vh;
  max-width: 24rem;
  overflow-y: auto;
  width: calc(100vw - 2rem);
}

.dev-switcher__modal-header {
  align-items: center;
  border-bottom: 1px solid var(--dev-border);
  display: flex;
  justify-content: space-between;
  padding: 0.875rem 1rem;
}

.dev-switcher__modal-title {
  color: var(--dev-text);
  font-family: 'DM Sans', ui-sans-serif, sans-serif;
  font-size: 1rem;
  font-weight: 700;
  margin: 0;
}

.dev-switcher__modal-close {
  align-items: center;
  background: transparent;
  border: 0;
  border-radius: 0.5rem;
  color: var(--dev-muted);
  cursor: pointer;
  display: flex;
  font-size: 1.25rem;
  height: 2rem;
  justify-content: center;
  padding: 0;
  width: 2rem;
}

.dev-switcher__modal-close:hover {
  background: rgba(30, 41, 59, 0.8);
  color: var(--dev-text);
}

.dev-switcher__modal-body {
  padding: 1rem;
}

.dev-switcher__modal-loading {
  color: var(--dev-muted);
  font-size: 0.875rem;
  margin: 0;
}

.dev-switcher__modal-form {
  display: grid;
  gap: 0.75rem;
}

.dev-switcher__modal-form .dev-switcher__input {
  margin-bottom: 0;
}

.dev-switcher__modal-label {
  color: var(--dev-accent);
  display: block;
  font-size: 0.75rem;
  font-weight: 700;
  letter-spacing: 0.05em;
  text-transform: uppercase;
}

.dev-switcher__modal-hint {
  color: var(--dev-muted);
  font-size: 0.8125rem;
  margin: 0;
}

.dev-switcher__modal-error {
  color: var(--dev-danger);
  font-size: 0.8125rem;
  margin: 0.75rem 0 0;
}

.dev-switcher__modal-success {
  color: #86efac;
  font-size: 0.8125rem;
  margin: 0.75rem 0 0;
}

.dev-switcher__modal-footer {
  border-top: 1px solid var(--dev-border);
  display: flex;
  gap: 0.75rem;
  justify-content: flex-end;
  padding: 0.875rem 1rem;
}

.dev-switcher__modal-button {
  background: var(--dev-accent);
  border: 0;
  border-radius: 0.625rem;
  color: #0f172a;
  cursor: pointer;
  font: inherit;
  font-size: 0.875rem;
  font-weight: 700;
  min-height: 2.25rem;
  padding: 0.5rem 1rem;
  transition: background-color 0.15s ease;
}

.dev-switcher__modal-button:hover:not(:disabled) {
  background: var(--dev-accent-hover);
}

.dev-switcher__modal-button:disabled {
  cursor: not-allowed;
  opacity: 0.6;
}

.dev-switcher__modal-button--secondary {
  background: rgba(30, 41, 59, 0.8);
  border: 1px solid var(--dev-border);
  color: var(--dev-text);
}

.dev-switcher__modal-button--secondary:hover:not(:disabled) {
  background: rgba(51, 65, 85, 0.9);
}

.dev-switcher__modal-button--danger {
  background: rgba(248, 113, 113, 0.9);
  color: #0f172a;
}

.dev-switcher__modal-button--danger:hover:not(:disabled) {
  background: #f87171;
}

.dev-modal-enter-active,
.dev-modal-leave-active {
  transition: opacity 0.2s ease;
}

.dev-modal-enter-from,
.dev-modal-leave-to {
  opacity: 0;
}

@media (max-width: 640px) {
  .dev-switcher {
    bottom: 0;
    left: 0;
    right: 0;
  }

  .dev-switcher__toggle {
    border-bottom-left-radius: 0;
    border-bottom-right-radius: 0;
    bottom: 0;
    margin: 0 0.75rem;
    position: absolute;
    right: 0;
  }

  .dev-switcher__panel {
    border-bottom-left-radius: 0;
    border-bottom-right-radius: 0;
    margin: 0;
    max-height: 60vh;
    max-width: none;
    min-width: auto;
    width: 100%;
  }

  .dev-switcher--expanded .dev-switcher__toggle {
    border-bottom: 0;
    border-bottom-left-radius: 0;
    border-bottom-right-radius: 0;
  }
}

@media (min-width: 641px) {
  .dev-switcher--expanded .dev-switcher__toggle {
    border-bottom-left-radius: 0;
    border-bottom-right-radius: 0;
  }

  .dev-switcher--expanded .dev-switcher__panel {
    border-top-left-radius: 0;
  }
}
</style>
