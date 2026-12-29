<script setup lang="ts">
import { onMounted, onUnmounted, ref, computed, type Component } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { useI18n } from 'vue-i18n'

import Button from '@/components/Button.vue'
import Input from '@/components/Input.vue'
import LoadingSpinner from '@/components/LoadingSpinner.vue'
import Modal from '@/components/Modal.vue'
import {
  Award,
  Copy,
  Crosshair,
  Crown,
  Link,
  LogOut,
  Maximize2,
  Minimize2,
  ShieldQuestion,
  Swords,
} from '@lucide/vue'
import { formatTimeOfDay, useSafeTime } from '@/composables/useSafeTime'
import { useGameSignalR } from '@/composables/useSignalR'
import { useToast } from '@/composables/useToast'
import { useAuthStore, useFeedStore, useGameStore, useLeaderboardStore } from '@/stores'
import {
  FeedEventType,
  GameStatus,
  canEndGame,
  canStartGame,
  gameRoleLabel,
  gameStatusLabel,
  isGameAdmin,
  type FeedEntryDto,
} from '@/types'
import { formatRelativeTime } from '@/utils/format'

const route = useRoute()
const router = useRouter()
const { t, locale } = useI18n()
const gameStore = useGameStore()
const authStore = useAuthStore()
const leaderboardStore = useLeaderboardStore()
const feedStore = useFeedStore()

const gameId = computed(() => route.params.id as string)
const copiedCode = ref(false)
const copiedLink = ref(false)
const showEndGameModal = ref(false)
const showLeaveModal = ref(false)
const { toast } = useToast()
const newDurationHours = ref('24')
const safeTimeBlocks = computed(() => gameStore.currentGame?.safeTimeBlocks ?? [])
const { isInSafeTime: isSafeTimeActive, currentBlock: activeSafeTimeBlock } =
  useSafeTime(safeTimeBlocks)

const safeTimeEndFormatted = computed(() => {
  if (!activeSafeTimeBlock.value) return ''
  return formatTimeOfDay(activeSafeTimeBlock.value.endTime)
})

const leaveConfirmMessage = computed(() =>
  t(
    gameStore.currentGame?.status === GameStatus.Active
      ? 'gameDetail.leaveConfirmActive'
      : 'gameDetail.leaveConfirm',
  ),
)

useGameSignalR(gameId.value)

const feedIcons: Record<FeedEventType, Component> = {
  [FeedEventType.TagConfirmed]: Swords,
  [FeedEventType.TagDenied]: ShieldQuestion,
  [FeedEventType.LeadChange]: Crown,
  [FeedEventType.BadgeAwarded]: Award,
}

const feedRowClasses: Record<FeedEventType, string> = {
  [FeedEventType.TagConfirmed]: 'feed-row--confirmed',
  [FeedEventType.TagDenied]: 'feed-row--denied',
  [FeedEventType.LeadChange]: 'feed-row--lead',
  [FeedEventType.BadgeAwarded]: 'feed-row--badge',
}

function feedIcon(type: FeedEventType): Component {
  return feedIcons[type] ?? Swords
}

function feedRowClass(type: FeedEventType): string {
  return feedRowClasses[type] ?? ''
}

// Stories are stored in English and Dutch; older entries have no Dutch text yet.
function feedText(entry: FeedEntryDto): string {
  return locale.value === 'nl' ? (entry.textNl ?? entry.text) : entry.text
}

// The compact window can be expanded into a full-screen view of the same list.
const isFeedExpanded = ref(false)

function toggleFeedExpanded() {
  isFeedExpanded.value = !isFeedExpanded.value
}

function onWindowKeydown(event: KeyboardEvent) {
  if (event.key === 'Escape' && isFeedExpanded.value) {
    isFeedExpanded.value = false
  }
}

// Relative timestamps ("5m") are computed against this, so refresh it every
// minute to keep them honest while the page stays open.
const now = ref(new Date())
let nowTimer: ReturnType<typeof setInterval> | null = null

onMounted(async () => {
  nowTimer = setInterval(() => {
    now.value = new Date()
  }, 60_000)
  window.addEventListener('keydown', onWindowKeydown)

  await Promise.all([
    gameStore.loadGame(gameId.value),
    leaderboardStore.loadLeaderboard(gameId.value).catch(() => undefined),
    feedStore.loadFeed(gameId.value).catch(() => undefined),
  ])
})

onUnmounted(() => {
  if (nowTimer !== null) {
    clearInterval(nowTimer)
    nowTimer = null
  }
  window.removeEventListener('keydown', onWindowKeydown)
  // Never show another game's stories when this page is opened again.
  feedStore.clear()
})

async function onLoadMoreFeed() {
  try {
    await feedStore.loadMore(gameId.value)
  } catch {
    // The store keeps the message for display; the button stays available to retry.
  }
}

async function copyInviteCode() {
  if (!gameStore.currentGame) return
  try {
    await navigator.clipboard.writeText(gameStore.currentGame.inviteCode)
    copiedCode.value = true
    setTimeout(() => (copiedCode.value = false), 2000)
  } catch {
    // ignore
  }
}

async function copyInviteLink() {
  if (!gameStore.currentGame) return
  const inviteLink = `${window.location.origin}/invite/${gameStore.currentGame.inviteCode}`
  try {
    await navigator.clipboard.writeText(inviteLink)
    copiedLink.value = true
    setTimeout(() => (copiedLink.value = false), 2000)
  } catch {
    // ignore
  }
}

async function onStart() {
  try {
    await gameStore.startGame(gameId.value)
  } catch (err) {
    if (err instanceof Error) {
      toast(err.message, 'error')
    }
  }
}

function onEnd() {
  showEndGameModal.value = true
}

async function confirmEnd() {
  showEndGameModal.value = false
  try {
    await gameStore.endGame(gameId.value)
  } catch (err) {
    if (err instanceof Error) {
      toast(err.message, 'error')
    }
  }
}

async function onUpdateDuration() {
  if (!newDurationHours.value) return
  try {
    await gameStore.updateDuration(gameId.value, Number(newDurationHours.value))
  } catch (err) {
    if (err instanceof Error) {
      toast(err.message, 'error')
    }
  }
}

async function onExtend(minutes: number) {
  try {
    await gameStore.extendDuration(gameId.value, minutes)
  } catch (err) {
    if (err instanceof Error) {
      toast(err.message, 'error')
    }
  }
}

function onLeave() {
  showLeaveModal.value = true
}

async function confirmLeave() {
  showLeaveModal.value = false
  try {
    await gameStore.leaveGame(gameId.value)
    if (gameStore.currentGame?.status !== GameStatus.Active) {
      await router.push('/')
    }
  } catch (err) {
    if (err instanceof Error) {
      toast(err.message, 'error')
    }
  }
}

async function onRejoin() {
  try {
    await gameStore.rejoinGame(gameId.value)
  } catch (err) {
    if (err instanceof Error) {
      toast(err.message, 'error')
    }
  }
}

const myScore = computed(() => {
  const playerId = authStore.player?.id
  if (!playerId || !leaderboardStore.entries.length) return 0
  const entry = leaderboardStore.entries.find((e) => e.player.id === playerId)
  return entry?.score ?? 0
})

const myRank = computed(() => {
  const playerId = authStore.player?.id
  if (!playerId || !leaderboardStore.entries.length) return null
  const index = leaderboardStore.entries.findIndex((e) => e.player.id === playerId)
  return index >= 0 ? index + 1 : null
})

const formattedScheduledEndAt = computed(() => {
  if (!gameStore.currentGame?.scheduledEndAt) return t('gameDetail.noScheduledEnd')
  return new Date(gameStore.currentGame.scheduledEndAt).toLocaleString()
})
</script>

<template>
  <section class="page-section">
    <div v-if="gameStore.currentGame">
      <div class="game-header">
        <div>
          <p class="eyebrow">
            {{ gameStatusLabel(gameStore.currentGame.status) }}
          </p>
          <h1>{{ gameStore.currentGame.name }}</h1>
          <p class="game-meta">
            {{ gameRoleLabel(gameStore.currentGame.myRole) }} ·
            {{ gameStore.currentGame.participantCount }} {{ $t('common.players') }}
          </p>
        </div>
        <div class="game-actions">
          <Button
            v-if="canStartGame(gameStore.currentGame.myRole, gameStore.currentGame.status)"
            size="large"
            @click="onStart"
          >
            {{ $t('gameDetail.startGame') }}
          </Button>
        </div>
      </div>

      <div
        v-if="
          gameStore.currentGame.status === GameStatus.Active &&
            !gameStore.currentGame.isParticipating
        "
        class="left-banner"
      >
        <p>{{ $t('gameDetail.youLeftGame') }}</p>
      </div>

      <div
        v-if="
          gameStore.currentGame.status === GameStatus.Active &&
            isSafeTimeActive
        "
        class="safe-time-banner"
      >
        <p>{{ $t('gameDetail.safeTimeActive', { endTime: safeTimeEndFormatted }) }}</p>
      </div>

      <section
        class="feed"
        :class="{ 'feed--expanded': isFeedExpanded }"
        :role="isFeedExpanded ? 'dialog' : undefined"
        :aria-modal="isFeedExpanded ? 'true' : undefined"
        aria-labelledby="feed-title"
      >
        <div class="feed-panel">
          <div class="feed-bar">
            <h2
              id="feed-title"
              class="feed-title"
            >
              {{ $t('feed.title') }}
            </h2>
            <button
              type="button"
              class="feed-toggle"
              :aria-label="isFeedExpanded ? $t('feed.minimize') : $t('feed.maximize')"
              :aria-expanded="isFeedExpanded"
              @click="toggleFeedExpanded"
            >
              <Minimize2
                v-if="isFeedExpanded"
                :size="18"
                aria-hidden="true"
              />
              <Maximize2
                v-else
                :size="16"
                aria-hidden="true"
              />
            </button>
          </div>

          <div class="feed-window">
            <p
              v-if="feedStore.isLoading && feedStore.entries.length === 0"
              class="feed-placeholder"
            >
              {{ $t('feed.loading') }}
            </p>
            <p
              v-else-if="feedStore.error && feedStore.entries.length === 0"
              class="feed-placeholder"
            >
              {{ $t('feed.loadError') }}
            </p>
            <p
              v-else-if="feedStore.entries.length === 0"
              class="feed-placeholder feed-empty"
            >
              {{ $t('feed.empty') }}
            </p>
            <TransitionGroup
              v-else
              name="feed"
              tag="ul"
              class="feed-list"
            >
              <li
                v-for="entry in feedStore.entries"
                :key="entry.id"
                class="feed-row"
                :class="feedRowClass(entry.type)"
              >
                <span
                  class="feed-icon"
                  aria-hidden="true"
                >
                  <component
                    :is="feedIcon(entry.type)"
                    :size="13"
                  />
                </span>
                <p class="feed-line">
                  {{ feedText(entry) }}
                  <time
                    class="feed-time"
                    :datetime="entry.createdAt"
                  >— {{ formatRelativeTime(entry.createdAt, t, now) }}</time>
                </p>
              </li>
            </TransitionGroup>

            <p
              v-if="feedStore.error && feedStore.entries.length > 0"
              class="feed-error"
            >
              {{ $t('feed.loadError') }}
            </p>

            <Button
              v-if="feedStore.hasMore"
              variant="ghost"
              full-width
              class="feed-more"
              :loading="feedStore.isLoading"
              @click="onLoadMoreFeed"
            >
              {{ $t('feed.loadMore') }}
            </Button>
          </div>
        </div>
      </section>

      <div
        v-if="
          gameStore.currentGame.status === GameStatus.Active &&
            gameStore.currentGame.isParticipating
        "
        class="hero-section"
      >
        <div class="score-board">
          <div class="score-content">
            <div class="score-header">
              <span class="score-label">{{ $t('gameDetail.yourScore') }}</span>
            </div>
            <div class="score-value-row">
              <div class="score-value">
                {{ myScore }}
              </div>
              <div class="score-unit">
                {{ $t('common.pts') }}
              </div>
            </div>
          </div>
          <div v-if="myRank !== null" class="rank-content">
            <div class="rank-header">
              <span class="rank-label">{{ $t('gameDetail.yourRank') }}</span>
            </div>
            <div class="rank-value-row">
              <div class="rank-value">
                <span class="rank-hash">#</span>{{ myRank }}
              </div>
            </div>
          </div>
        </div>
        <Button
          size="large"
          full-width
          class="assignment-button"
          :disabled="isSafeTimeActive"
          @click="router.push(`/games/${gameId}/assignment`)"
        >
          <Crosshair
            :size="24"
            aria-hidden="true"
          />
          {{ $t('gameDetail.myAssignment') }}
        </Button>
      </div>

      <div
        v-if="gameStore.currentGame.safeTimeBlocks.length > 0"
        class="safe-times"
      >
        <h2>{{ $t('gameDetail.safeTimes') }}</h2>
        <ul class="safe-time-list">
          <li
            v-for="block in gameStore.currentGame.safeTimeBlocks"
            :key="block.id"
            class="safe-time-item"
          >
            <span>{{ formatTimeOfDay(block.startTime) }} – {{ formatTimeOfDay(block.endTime) }}</span>
          </li>
        </ul>
      </div>

      <div class="invite-card">
        <div>
          <p class="invite-label">
            {{ $t('gameDetail.inviteCode') }}
          </p>
          <p class="invite-code">
            {{ gameStore.currentGame.inviteCode }}
          </p>
        </div>
        <div class="invite-actions">
          <Button
            variant="secondary"
            :title="$t('gameDetail.copyInviteCode')"
            @click="copyInviteCode"
          >
            <Copy :size="18" />
            {{ copiedCode ? $t('common.copied') : '' }}
          </Button>
          <Button
            variant="secondary"
            :title="$t('gameDetail.copyInviteLink')"
            @click="copyInviteLink"
          >
            <Link :size="18" />
            {{ copiedLink ? $t('common.copied') : '' }}
          </Button>
        </div>
      </div>

      <div class="detail-grid">
        <div class="detail-card">
          <p class="detail-label">
            {{ $t('gameDetail.pointsPerTag') }}
          </p>
          <p class="detail-value">
            {{ gameStore.currentGame.basePointsPerTag }}
          </p>
        </div>
        <div class="detail-card">
          <p class="detail-label">
            {{ $t('gameDetail.scheduledEnd') }}
          </p>
          <p class="detail-value">
            {{ formattedScheduledEndAt }}
          </p>
        </div>
      </div>

      <div class="action-grid">
        <Button
          variant="secondary"
          size="large"
          full-width
          @click="router.push(`/games/${gameId}/leaderboard`)"
        >
          {{ $t('gameDetail.leaderboard') }}
        </Button>
      </div>

      <div
        v-if="isGameAdmin(gameStore.currentGame.myRole)"
        class="admin-section"
      >
        <div
          v-if="gameStore.currentGame.status === GameStatus.NotStarted"
          class="participation-card"
        >
          <p class="participation-label">
            {{ $t('gameDetail.participationLabel') }}
          </p>
          <label class="toggle-row">
            <span class="toggle-text">{{
              gameStore.currentGame.isParticipating
                ? $t('gameDetail.participating')
                : $t('gameDetail.notParticipating')
            }}</span>
            <div class="toggle-switch">
              <input
                type="checkbox"
                class="toggle-input"
                :checked="gameStore.currentGame.isParticipating"
                @change="
                  gameStore.setParticipation(gameId, ($event.target as HTMLInputElement).checked)
                "
              >
              <span class="toggle-slider" />
            </div>
          </label>
          <p class="min-participants-note">
            {{ $t('gameDetail.minParticipants') }}
          </p>
        </div>

        <div
          v-if="gameStore.currentGame.status === GameStatus.NotStarted"
          class="duration-card"
        >
          <p class="duration-label">
            {{ $t('gameDetail.duration') }}
          </p>
          <div class="duration-edit">
            <Input
              v-model="newDurationHours"
              :label="$t('gameDetail.durationHours')"
              type="number"
              inputmode="numeric"
              min="1"
            />
            <Button
              variant="secondary"
              :loading="gameStore.isLoading"
              @click="onUpdateDuration"
            >
              {{ $t('gameDetail.updateDuration') }}
            </Button>
          </div>
        </div>

        <div
          v-if="gameStore.currentGame.status === GameStatus.Active"
          class="extend-card"
        >
          <p class="extend-label">
            {{ $t('gameDetail.extendGame') }}
          </p>
          <div class="extend-buttons">
            <Button
              variant="secondary"
              :loading="gameStore.isLoading"
              @click="onExtend(5)"
            >
              {{ $t('gameDetail.extend5min') }}
            </Button>
            <Button
              variant="secondary"
              :loading="gameStore.isLoading"
              @click="onExtend(60)"
            >
              {{ $t('gameDetail.extend1hour') }}
            </Button>
            <Button
              variant="secondary"
              :loading="gameStore.isLoading"
              @click="onExtend(1440)"
            >
              {{ $t('gameDetail.extend1day') }}
            </Button>
          </div>
        </div>

        <Button
          variant="secondary"
          size="large"
          full-width
          @click="router.push(`/games/${gameId}/admin`)"
        >
          {{ $t('gameDetail.adminPanel') }}
        </Button>
      </div>

      <!-- Leave/Rejoin button based on participation status -->
      <div v-if="gameStore.currentGame.status === GameStatus.Active">
        <div
          v-if="gameStore.currentGame.isParticipating"
          class="leave-section"
        >
          <Button
            variant="secondary"
            size="large"
            full-width
            class="leave-button"
            @click="onLeave"
          >
            <LogOut
              :size="24"
              aria-hidden="true"
            />
            {{ $t('gameDetail.leaveGame') }}
          </Button>
        </div>
        <Button
          v-else
          variant="secondary"
          size="large"
          full-width
          @click="onRejoin"
        >
          {{ $t('gameDetail.rejoinGame') }}
        </Button>
      </div>

      <!-- End game action (admin only, active game) -->
      <div
        v-if="canEndGame(gameStore.currentGame.myRole, gameStore.currentGame.status)"
        class="end-game-action"
      >
        <Button
          variant="danger"
          size="large"
          full-width
          @click="onEnd"
        >
          {{ $t('gameDetail.endGame') }}
        </Button>
      </div>

      <!-- End game confirmation dialog -->
      <Modal
        :open="showEndGameModal"
        :title="$t('gameDetail.endGame')"
        @close="showEndGameModal = false"
      >
        <p>{{ $t('gameDetail.endGameConfirm') }}</p>
        <template #footer>
          <Button
            variant="secondary"
            @click="showEndGameModal = false"
          >
            {{ $t('common.cancel') }}
          </Button>
          <Button
            variant="danger"
            :loading="gameStore.isLoading"
            @click="confirmEnd"
          >
            {{ $t('common.confirm') }}
          </Button>
        </template>
      </Modal>

      <!-- Leave game confirmation dialog -->
      <Modal
        :open="showLeaveModal"
        :title="$t('gameDetail.leaveGame')"
        @close="showLeaveModal = false"
      >
        <p>{{ leaveConfirmMessage }}</p>
        <template #footer>
          <Button
            variant="secondary"
            @click="showLeaveModal = false"
          >
            {{ $t('common.cancel') }}
          </Button>
          <Button
            variant="danger"
            :loading="gameStore.isLoading"
            @click="confirmLeave"
          >
            {{ $t('common.confirm') }}
          </Button>
        </template>
      </Modal>
    </div>

    <LoadingSpinner v-else-if="gameStore.isLoading" />
    <div
      v-else
      class="empty"
    >
      <p>{{ $t('gameDetail.notFound') }}</p>
      <Button @click="router.push('/')">
        {{ $t('common.backHome') }}
      </Button>
    </div>
  </section>
</template>

<style scoped>
.game-header {
  display: grid;
  gap: 1rem;
  margin-bottom: 1.5rem;
}

.game-meta {
  color: var(--text-muted);
  margin: 0.5rem 0 0;
}

.left-banner {
  background: var(--warning-bg);
  border: 1px solid var(--warning);
  border-radius: 0.75rem;
  color: var(--warning-text);
  padding: 0.75rem 1rem;
  margin-bottom: 1.5rem;
  text-align: center;
}

.left-banner p {
  margin: 0;
  font-weight: 500;
}

.safe-time-banner {
  background: var(--warning-bg);
  border: 1px solid var(--warning);
  border-radius: 0.75rem;
  color: var(--warning-text);
  padding: 0.75rem 1rem;
  margin-bottom: 1.5rem;
  text-align: center;
}

.safe-time-banner p {
  margin: 0;
  font-weight: 500;
}

.game-actions {
  display: flex;
  gap: 0.75rem;
}

.hero-section {
  background: var(--surface);
  border: 1px solid var(--border);
  border-radius: var(--radius-lg);
  display: grid;
  gap: 1.25rem;
  margin-bottom: 1.5rem;
  padding: 1.5rem;
}

.score-board {
  display: flex;
  align-items: flex-start;
  justify-content: center;
  gap: 2rem;
  padding: 0.75rem 0;
}

.score-content {
  display: flex;
  flex-direction: column;
  align-items: center;
  gap: 0.5rem;
}

.score-header,
.rank-header {
  color: var(--primary);
  font-size: 0.9375rem;
  font-weight: 700;
  letter-spacing: 0.06em;
  text-transform: uppercase;
}

.score-value-row {
  display: flex;
  align-items: flex-end;
  gap: 0.375rem;
}

.score-value {
  color: var(--text);
  font-size: 3.5rem;
  font-weight: 800;
  line-height: 1;
}

.score-unit {
  color: var(--text-muted);
  font-size: 1rem;
  font-weight: 600;
  margin-bottom: 0.25rem;
}

.rank-content {
  display: flex;
  flex-direction: column;
  align-items: center;
  gap: 0.5rem;
}

.rank-value-row {
  display: flex;
  align-items: flex-end;
  gap: 0.375rem;
}

.rank-value {
  color: var(--text);
  font-size: 3.5rem;
  font-weight: 700;
  line-height: 1;
  font-family: 'Roboto Slab', serif;
}

.rank-hash {
  color: var(--text-muted);
  font-size: 2rem;
  font-weight: 600;
  margin-right: 0.25rem;
  align-self: flex-end;
  margin-bottom: 0.375rem;
}

.hero-section .assignment-button {
  font-size: 1.25rem;
  gap: 0.75rem;
  min-height: 4rem;
}

.invite-card {
  align-items: center;
  background: var(--surface);
  border: 1px solid var(--border);
  border-radius: 1rem;
  display: flex;
  justify-content: space-between;
  gap: 1rem;
  padding: 1.25rem;
  margin-bottom: 1.5rem;
}

.invite-label {
  color: var(--text-muted);
  font-size: 0.875rem;
  margin: 0;
}

.invite-code {
  font-family: ui-monospace, SFMono-Regular, Menlo, Monaco, Consolas, monospace;
  font-size: 1.5rem;
  font-weight: 700;
  margin: 0.25rem 0 0;
}

.invite-actions {
  align-items: center;
  display: flex;
  gap: 0.5rem;
}

.detail-grid {
  display: grid;
  gap: 0.75rem;
  grid-template-columns: repeat(2, 1fr);
  margin-bottom: 1.5rem;
}

.detail-card {
  background: var(--surface);
  border: 1px solid var(--border);
  border-radius: 1rem;
  padding: 1rem;
}

.detail-label {
  color: var(--text-muted);
  font-size: 0.75rem;
  font-weight: 700;
  margin: 0;
  text-transform: uppercase;
}

.detail-value {
  font-size: 1rem;
  font-weight: 600;
  margin: 0.25rem 0 0;
}

.safe-times {
  margin-bottom: 1.5rem;
}

.safe-times h2 {
  font-size: 1.125rem;
  margin: 0 0 0.75rem;
}

.safe-time-list {
  display: grid;
  gap: 0.5rem;
  list-style: none;
  margin: 0;
  padding: 0;
}

.safe-time-item {
  align-items: center;
  background: var(--surface);
  border: 1px solid var(--border);
  border-radius: 0.75rem;
  display: flex;
  gap: 0.75rem;
  justify-content: space-between;
  padding: 0.75rem 1rem;
}

.action-grid {
  display: grid;
  gap: 0.75rem;
  margin-bottom: 1.5rem;
}

.feed {
  margin-bottom: 1.5rem;
}

.feed-panel {
  background: var(--surface);
  border: 1px solid var(--border);
  border-radius: 1rem;
  overflow: hidden;
}

.feed-bar {
  align-items: center;
  display: flex;
  gap: 0.5rem;
  justify-content: space-between;
  padding: 0.25rem 0.25rem 0.375rem 0.875rem;
}

.feed-title {
  font-size: 1rem;
  margin: 0;
}

.feed-toggle {
  align-items: center;
  background: transparent;
  border: 0;
  border-radius: 0.5rem;
  color: var(--text-muted);
  cursor: pointer;
  display: flex;
  flex-shrink: 0;
  height: 2.25rem;
  justify-content: center;
  padding: 0;
  width: 2.25rem;
}

.feed-toggle:hover {
  background: var(--surface-muted);
  color: var(--text);
}

.feed-toggle:focus-visible {
  outline: 3px solid var(--focus);
  outline-offset: 2px;
}

/* The window scrolls on its own; the page keeps flowing underneath. */
.feed-window {
  height: 14rem;
  overflow-y: auto;
  overscroll-behavior: contain;
  padding: 0 0.875rem 0.625rem;
}

.feed-list {
  display: grid;
  gap: 0.125rem;
  list-style: none;
  margin: 0;
  padding: 0;
}

.feed-row {
  align-items: flex-start;
  display: flex;
  gap: 0.5rem;
  padding: 0.1875rem 0;
}

.feed-icon {
  color: var(--text-faint);
  display: inline-flex;
  flex-shrink: 0;
  margin-top: 0.1875rem;
}

.feed-line {
  color: var(--text);
  font-size: 0.875rem;
  line-height: 1.35;
  margin: 0;
  min-width: 0;
  overflow-wrap: anywhere;
}

.feed-time {
  color: var(--text-muted);
  white-space: nowrap;
}

/* A denied tag is vague news: keep it quiet. */
.feed-row--denied .feed-line {
  color: var(--text-muted);
}

/* A new leader is the exciting one. */
.feed-row--lead .feed-icon,
.feed-row--lead .feed-line {
  color: var(--primary);
}

.feed-row--lead .feed-line {
  font-weight: 700;
}

/* Badges are achievements: give them a subtle highlight like the lead change. */
.feed-row--badge .feed-icon,
.feed-row--badge .feed-line {
  color: var(--primary);
}

.feed-row--badge .feed-line {
  font-weight: 600;
}

.feed-placeholder {
  align-items: center;
  color: var(--text-muted);
  display: flex;
  font-size: 0.875rem;
  margin: 0;
  min-height: 100%;
}

.feed-error {
  color: var(--text-muted);
  font-size: 0.8125rem;
  margin: 0;
  padding: 0.25rem 0;
  text-align: center;
}

.feed-window .feed-more {
  font-size: 0.8125rem;
  margin-top: 0.25rem;
  min-height: 2.25rem;
  padding: 0.375rem 0.75rem;
}

.feed-enter-active {
  transition:
    opacity 0.2s ease,
    transform 0.2s ease;
}

.feed-enter-from {
  opacity: 0;
  transform: translateY(-0.25rem);
}

@media (prefers-reduced-motion: reduce) {
  .feed-enter-active {
    transition: none;
  }
}

/* Expanded: the same window becomes a full-screen view of the feed. */
.feed--expanded {
  background: var(--background);
  display: flex;
  flex-direction: column;
  inset: 0;
  margin: 0;
  position: fixed;
  z-index: 100;
}

.feed--expanded .feed-panel {
  background: var(--background);
  border: 0;
  border-radius: 0;
  display: flex;
  flex: 1;
  flex-direction: column;
  min-height: 0;
}

.feed--expanded .feed-bar {
  border-bottom: 1px solid var(--border);
  padding: 0.75rem 1rem;
}

.feed--expanded .feed-title {
  font-size: 1.125rem;
}

.feed--expanded .feed-toggle {
  height: 2.75rem;
  width: 2.75rem;
}

.feed--expanded .feed-window {
  flex: 1 1 auto;
  height: auto;
  min-height: 0;
  padding: 0.75rem max(1rem, calc((100% - 48rem) / 2)) 1.5rem;
}

.feed--expanded .feed-line {
  font-size: 0.9375rem;
}

.feed--expanded .feed-row {
  padding: 0.25rem 0;
}

.admin-section {
  margin-bottom: 1.5rem;
}

.participation-card {
  background: var(--surface);
  border: 1px solid var(--border);
  border-radius: 1rem;
  padding: 1rem 1.25rem;
  margin-bottom: 1.5rem;
}

.participation-label {
  color: var(--text-muted);
  font-size: 0.75rem;
  font-weight: 700;
  margin: 0 0 0.5rem;
  text-transform: uppercase;
}

.toggle-row {
  align-items: center;
  cursor: pointer;
  display: flex;
  justify-content: space-between;
  gap: 1rem;
}

.toggle-text {
  color: var(--text-secondary);
  font-size: 0.9375rem;
  font-weight: 500;
}

.toggle-switch {
  flex-shrink: 0;
  height: 1.5rem;
  position: relative;
  width: 2.75rem;
}

.toggle-input {
  height: 0;
  margin: 0;
  opacity: 0;
  position: absolute;
  width: 0;
}

.toggle-slider {
  background: var(--toggle-bg);
  border-radius: 1.5rem;
  bottom: 0;
  cursor: pointer;
  left: 0;
  position: absolute;
  right: 0;
  top: 0;
  transition: background-color 0.2s;
}

.toggle-slider::before {
  background: var(--text-inverse);
  border-radius: 50%;
  content: '';
  height: 1.125rem;
  left: 0.1875rem;
  position: absolute;
  top: 0.1875rem;
  transition: transform 0.2s;
  width: 1.125rem;
}

.toggle-input:checked + .toggle-slider {
  background: var(--toggle-active);
}

.toggle-input:checked + .toggle-slider::before {
  transform: translateX(1.25rem);
}

.toggle-input:focus-visible + .toggle-slider {
  outline: 2px solid var(--primary);
  outline-offset: 2px;
}

.min-participants-note {
  color: var(--text-faint);
  font-size: 0.8125rem;
  margin: 0.5rem 0 0;
}

.duration-card,
.extend-card {
  background: var(--surface);
  border: 1px solid var(--border);
  border-radius: 1rem;
  padding: 1rem 1.25rem;
  margin-bottom: 1.5rem;
}

.duration-label,
.extend-label {
  color: var(--text-muted);
  font-size: 0.75rem;
  font-weight: 700;
  margin: 0 0 0.75rem;
  text-transform: uppercase;
}

.duration-edit {
  display: flex;
  gap: 0.75rem;
  align-items: flex-end;
}

.extend-buttons {
  display: flex;
  gap: 0.75rem;
  flex-wrap: wrap;
}

.empty {
  color: var(--text-muted);
  padding: 2rem 0;
  text-align: center;
}

.empty p {
  margin-bottom: 1rem;
}

.end-game-action {
  margin-top: 1rem;
}

.leave-section {
  border-top: 1px solid var(--border);
  margin-top: 0.75rem;
  padding-top: 0.75rem;
}

.leave-button {
  background: var(--surface);
  border: 2px solid var(--danger);
  color: var(--danger);
}

.leave-button:hover:not(:disabled) {
  background: var(--danger-bg);
}

:deep(.leave-button .button__content) {
  align-items: center;
  display: inline-flex;
  gap: 0.5rem;
}
</style>
