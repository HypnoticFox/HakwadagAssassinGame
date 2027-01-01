<script setup lang="ts">
import { Check, Eye, EyeOff, Pencil, Trash2, X } from '@lucide/vue'
import { computed, nextTick, onMounted, ref } from 'vue'
import { useRouter } from 'vue-router'
import { useI18n } from 'vue-i18n'

import { api } from '@/api/client'
import Button from '@/components/Button.vue'
import GameCard from '@/components/GameCard.vue'
import Input from '@/components/Input.vue'
import Modal from '@/components/Modal.vue'
import { useInstallPrompt } from '@/composables/useInstallPrompt'
import { usePushNotifications } from '@/composables/usePushNotifications'
import { useToast } from '@/composables/useToast'
import { useAuthStore, useGameStore } from '@/stores'
import type { RecentGame } from '@/stores/game'
import { GameRole, GameStatus, type GameDto } from '@/types'
import { isGameArchived } from '@/utils/archive'

const router = useRouter()
const { t } = useI18n()
const authStore = useAuthStore()
const gameStore = useGameStore()
const installPrompt = useInstallPrompt()
const push = usePushNotifications()

const joinModalOpen = ref(false)
const inviteCode = ref('')
const displayName = ref(authStore.player?.displayName || '')
const { toast } = useToast()

const isEditingName = ref(false)
const editName = ref(authStore.player?.displayName || '')
const isSavingName = ref(false)
const nameError = ref<string | null>(null)
const nameInputRef = ref<HTMLInputElement | null>(null)

const deleteGameId = ref<string | null>(null)
const deleteGameName = ref('')
const isDeleting = ref(false)

/** Only offer push enrollment while the app is running in standalone mode. */
const showEnableNotifications = computed(
  () => installPrompt.isStandalone.value && push.isSupported.value && !push.isSubscribed.value,
)

onMounted(async () => {
  try {
    await gameStore.loadMyGames()
  } catch (err) {
    if (err instanceof Error) {
      toast(err.message, 'error')
    }
  }
})

async function enableNotifications() {
  const ok = await push.registerSubscription()
  if (ok) {
    toast(t('notificationPrompt.enabled'), 'success')
  } else if (push.error.value) {
    toast(push.error.value, 'error')
  }
}

const sortedGames = computed(() => {
  return [...gameStore.recentGames].sort((a, b) => {
    const statusOrder = [GameStatus.Active, GameStatus.NotStarted, GameStatus.Ended]
    const aIndex = statusOrder.indexOf(a.status)
    const bIndex = statusOrder.indexOf(b.status)
    if (aIndex !== bIndex) return aIndex - bIndex
    return new Date(b.joinedAt).getTime() - new Date(a.joinedAt).getTime()
  })
})

const activeGames = computed(() => sortedGames.value.filter((game) => !isGameArchived(game)))
const archivedGames = computed(() => sortedGames.value.filter((game) => isGameArchived(game)))

function toCardGame(game: RecentGame): GameDto {
  return {
    id: game.id,
    name: game.name,
    inviteCode: '',
    status: game.status,
    createdAt: game.joinedAt,
    maxPlayers: game.maxPlayers,
    basePointsPerTag: game.basePointsPerTag,
    confirmationTimeout: '',
    assignmentCooldownMinutes: 0,
    playerCount: game.playerCount,
    participantCount: 0,
    isParticipating: false,
    myRole: game.myRole as GameRole,
    safeTimeBlocks: [],
    maxRerollsPerPlayer: 2,
    comebackThresholdTags: 2,
    comebackBonusPoints: 50,
    comebackWindowHours: 12,
    revengeBonusPoints: 50,
    grudgeOfferExpiryHours: 24,
    finalStretchHours: 2,
    isHidden: game.isHidden ?? false,
  }
}

function canDeleteGame(game: RecentGame): boolean {
  return game.myRole === GameRole.Creator && game.status === GameStatus.NotStarted
}

function canHideGame(game: RecentGame): boolean {
  return game.status === GameStatus.Ended && !game.isHidden
}

function openDeleteConfirm(game: RecentGame) {
  deleteGameId.value = game.id
  deleteGameName.value = game.name
}

async function confirmDelete() {
  if (!deleteGameId.value) return
  isDeleting.value = true
  try {
    await gameStore.deleteGame(deleteGameId.value)
    deleteGameId.value = null
    toast(t('home.deleteGameSuccess'), 'success')
  } catch (err) {
    if (err instanceof Error) {
      toast(err.message, 'error')
    }
  } finally {
    isDeleting.value = false
  }
}

async function hideGame(game: RecentGame) {
  try {
    await gameStore.setGameHidden(game.id, true)
  } catch (err) {
    if (err instanceof Error) {
      toast(err.message, 'error')
    }
  }
}

async function unhideGame(game: RecentGame) {
  try {
    await gameStore.setGameHidden(game.id, false)
  } catch (err) {
    if (err instanceof Error) {
      toast(err.message, 'error')
    }
  }
}

function navigateToGame(gameId: string) {
  void router.push(`/games/${gameId}`)
}

async function onJoin() {
  if (!inviteCode.value) return
  try {
    const game = await gameStore.joinGame(
      inviteCode.value,
      displayName.value || t('home.joinModal.defaultPlayerName'),
    )
    joinModalOpen.value = false
    inviteCode.value = ''
    await router.push(`/games/${game.id}`)
  } catch (err) {
    if (err instanceof Error) {
      toast(err.message, 'error')
    }
  }
}

async function startEditingName() {
  editName.value = authStore.player?.displayName || ''
  nameError.value = null
  isEditingName.value = true
  await nextTick()
  nameInputRef.value?.focus()
}

function cancelEditingName() {
  isEditingName.value = false
  nameError.value = null
}

async function saveName() {
  const trimmed = editName.value.trim()
  if (!trimmed) return
  isSavingName.value = true
  nameError.value = null
  try {
    const updated = await api.updatePlayer(trimmed)
    authStore.setPlayer(updated)
    isEditingName.value = false
  } catch (err) {
    if (err instanceof Error) {
      nameError.value = err.message
    }
  } finally {
    isSavingName.value = false
  }
}
</script>

<template>
  <section class="page-section">
    <div class="home-header">
      <div>
        <p class="eyebrow">
          {{ $t('home.eyebrow') }}
        </p>
        <h1>{{ $t('home.title') }}</h1>
        <p class="home-subtitle">
          {{ $t('home.subtitle') }}
        </p>
      </div>
      <div v-if="authStore.player" class="player-chip-wrapper">
        <div class="player-chip" :class="{ 'player-chip--editing': isEditingName }">
          <div class="player-chip-avatar">
            {{ authStore.player.displayName.charAt(0).toUpperCase() }}
          </div>

          <template v-if="!isEditingName">
            <span class="player-chip-name">{{ authStore.player.displayName }}</span>
            <button
              type="button"
              class="player-chip-action"
              :aria-label="$t('home.editDisplayName.label')"
              @click="startEditingName"
            >
              <Pencil :size="16" />
            </button>
          </template>

          <template v-else>
            <input
              ref="nameInputRef"
              v-model="editName"
              type="text"
              class="player-chip-input"
              :placeholder="$t('home.joinModal.displayNamePlaceholder')"
              :disabled="isSavingName"
              @keyup.enter="saveName"
              @keyup.escape="cancelEditingName"
            />
            <button
              type="button"
              class="player-chip-action player-chip-action--save"
              :aria-label="$t('common.save')"
              :disabled="isSavingName || !editName.trim()"
              @click="saveName"
            >
              <Check :size="18" />
            </button>
            <button
              type="button"
              class="player-chip-action player-chip-action--cancel"
              :aria-label="$t('common.cancel')"
              :disabled="isSavingName"
              @click="cancelEditingName"
            >
              <X :size="18" />
            </button>
          </template>
        </div>
        <p v-if="nameError" class="name-error" role="alert">
          {{ nameError }}
        </p>
      </div>
    </div>

    <div class="home-actions">
      <Button size="large" full-width @click="router.push('/games/create')">
        {{ $t('home.createGame') }}
      </Button>
      <Button variant="secondary" size="large" full-width @click="joinModalOpen = true">
        {{ $t('home.joinGame') }}
      </Button>
      <Button
        v-if="showEnableNotifications"
        variant="ghost"
        size="large"
        full-width
        @click="enableNotifications"
      >
        {{ $t('home.enableNotifications') }}
      </Button>
    </div>

    <div class="games-section">
      <h2>{{ $t('home.yourGames') }}</h2>
      <div v-if="sortedGames.length === 0" class="games-empty">
        <p>{{ $t('home.noGames') }}</p>
      </div>
      <template v-else>
        <div v-if="activeGames.length > 0" class="games-list">
          <div v-for="game in activeGames" :key="game.id" class="game-list-item">
            <GameCard :game="toCardGame(game)" @click="navigateToGame" />
            <div v-if="canDeleteGame(game) || canHideGame(game)" class="game-actions">
              <button
                v-if="canHideGame(game)"
                type="button"
                class="game-action"
                @click="hideGame(game)"
              >
                <EyeOff :size="16" />
                <span>{{ $t('home.hideGame') }}</span>
              </button>
              <button
                v-if="canDeleteGame(game)"
                type="button"
                class="game-action game-action--danger"
                @click="openDeleteConfirm(game)"
              >
                <Trash2 :size="16" />
                <span>{{ $t('home.deleteGame') }}</span>
              </button>
            </div>
          </div>
        </div>

        <div v-if="archivedGames.length > 0" class="archived-section">
          <h2 class="archived-heading">{{ $t('home.archived') }}</h2>
          <div class="games-list">
            <div v-for="game in archivedGames" :key="game.id" class="game-list-item">
              <GameCard :game="toCardGame(game)" @click="navigateToGame" />
              <div v-if="game.isHidden" class="game-actions">
                <button type="button" class="game-action" @click="unhideGame(game)">
                  <Eye :size="16" />
                  <span>{{ $t('home.unhideGame') }}</span>
                </button>
              </div>
            </div>
          </div>
        </div>
      </template>
    </div>

    <Modal :open="joinModalOpen" :title="$t('home.joinModal.title')" @close="joinModalOpen = false">
      <div class="join-form">
        <Input
          v-model="inviteCode"
          :label="$t('home.joinModal.inviteCode')"
          :placeholder="$t('home.joinModal.inviteCodePlaceholder')"
          required
        />
        <Input
          v-model="displayName"
          :label="$t('home.joinModal.displayName')"
          :placeholder="$t('home.joinModal.displayNamePlaceholder')"
          required
        />
        <Button full-width :loading="gameStore.isLoading" @click="onJoin">
          {{ $t('home.joinModal.join') }}
        </Button>
      </div>
    </Modal>

    <Modal
      :open="deleteGameId !== null"
      :title="$t('home.deleteConfirm.title')"
      @close="deleteGameId = null"
    >
      <p class="delete-confirm-text">
        {{ $t('home.deleteConfirm.message', { name: deleteGameName }) }}
      </p>
      <template #footer>
        <Button variant="secondary" @click="deleteGameId = null">
          {{ $t('common.cancel') }}
        </Button>
        <Button variant="danger" :loading="isDeleting" @click="confirmDelete">
          {{ $t('common.confirm') }}
        </Button>
      </template>
    </Modal>
  </section>
</template>

<style scoped>
.home-header {
  display: grid;
  gap: 1rem;
  margin-bottom: 1.5rem;
}

.home-header h1 {
  color: var(--text);
}

.home-subtitle {
  color: var(--text-muted);
  margin: 0.5rem 0 0;
}

.player-chip-wrapper {
  display: grid;
  gap: 0.5rem;
}

.player-chip {
  align-items: center;
  align-self: start;
  background: var(--surface);
  border: 1px solid var(--border);
  border-radius: var(--radius-full);
  display: flex;
  gap: 0.5rem;
  padding: 0.375rem 0.5rem 0.375rem 0.375rem;
  width: fit-content;
}

.player-chip--editing {
  border-radius: var(--radius);
  padding-right: 0.375rem;
}

.player-chip-avatar {
  align-items: center;
  background: var(--primary);
  border-radius: 50%;
  color: var(--text-inverse);
  display: flex;
  flex-shrink: 0;
  font-size: 0.75rem;
  font-weight: 700;
  height: 1.75rem;
  justify-content: center;
  width: 1.75rem;
}

.player-chip-name {
  font-size: 0.875rem;
  font-weight: 600;
}

.player-chip-action {
  align-items: center;
  background: transparent;
  border: 0;
  border-radius: 50%;
  color: var(--text-muted);
  cursor: pointer;
  display: flex;
  flex-shrink: 0;
  height: 2rem;
  justify-content: center;
  padding: 0;
  transition:
    background-color 0.15s ease,
    color 0.15s ease;
  width: 2rem;
}

.player-chip-action:hover:not(:disabled) {
  background: var(--surface-muted);
  color: var(--text);
}

.player-chip-action:focus-visible {
  outline: 3px solid var(--focus);
  outline-offset: 2px;
}

.player-chip-action:disabled {
  cursor: not-allowed;
  opacity: 0.5;
}

.player-chip-action--save {
  color: var(--success);
}

.player-chip-action--save:hover:not(:disabled) {
  background: var(--success-bg);
  color: var(--success);
}

.player-chip-action--cancel {
  color: var(--danger);
}

.player-chip-action--cancel:hover:not(:disabled) {
  background: var(--danger-bg);
  color: var(--danger);
}

.player-chip-input {
  appearance: none;
  background: var(--surface);
  border: 1px solid var(--border-input);
  border-radius: var(--radius-sm);
  color: var(--text);
  font-family: inherit;
  font-size: 0.875rem;
  font-weight: 600;
  min-height: 2rem;
  min-width: 6rem;
  padding: 0.375rem 0.5rem;
  width: 100%;
}

.player-chip-input:focus {
  border-color: var(--primary);
  box-shadow: 0 0 0 3px var(--primary-ring);
  outline: none;
}

.player-chip-input:disabled {
  opacity: 0.6;
}

.name-error {
  background: var(--danger-bg);
  border-radius: var(--radius-sm);
  color: var(--danger-text);
  font-size: 0.875rem;
  margin: 0;
  padding: 0.75rem;
}

.home-actions {
  display: grid;
  gap: 0.75rem;
  margin-bottom: 2rem;
}

.games-section h2 {
  color: var(--text);
  font-size: 1.125rem;
  margin: 0 0 0.75rem;
}

.games-list {
  display: grid;
  gap: 0.75rem;
}

.game-list-item {
  display: grid;
  gap: 0.5rem;
}

.game-actions {
  display: flex;
  gap: 0.5rem;
  justify-content: flex-end;
}

.game-action {
  align-items: center;
  background: transparent;
  border: 1px solid var(--border);
  border-radius: var(--radius-sm);
  color: var(--text-secondary);
  cursor: pointer;
  display: inline-flex;
  font-size: 0.8125rem;
  font-weight: 600;
  gap: 0.375rem;
  min-height: 2rem;
  padding: 0.25rem 0.75rem;
  transition:
    background-color 0.15s ease,
    color 0.15s ease;
}

.game-action:hover:not(:disabled) {
  background: var(--surface-muted);
  color: var(--text);
}

.game-action:focus-visible {
  outline: 3px solid var(--focus);
  outline-offset: 2px;
}

.game-action--danger {
  color: var(--danger);
}

.game-action--danger:hover:not(:disabled) {
  background: var(--danger-bg);
  color: var(--danger-text);
}

.archived-section {
  margin-top: 1.75rem;
}

.archived-heading {
  color: var(--text-muted);
  font-size: 1rem;
  margin: 0 0 0.75rem;
}

.delete-confirm-text {
  color: var(--text-secondary);
  margin: 0;
}

.games-empty {
  background: var(--surface);
  border: 1px solid var(--border);
  border-radius: 1rem;
  color: var(--text-muted);
  padding: 1.5rem;
  text-align: center;
}

.games-empty p {
  margin: 0;
}

.join-form {
  display: grid;
  gap: 1rem;
}
</style>
