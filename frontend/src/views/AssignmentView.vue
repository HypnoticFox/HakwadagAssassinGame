<script setup lang="ts">
import { computed, onMounted, ref, watch } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { useI18n } from 'vue-i18n'

import Button from '@/components/Button.vue'
import BackButton from '@/components/BackButton.vue'
import AssignmentCooldownTimer from '@/components/AssignmentCooldownTimer.vue'
import ConditionCard from '@/components/ConditionCard.vue'
import GrudgeOfferCard from '@/components/GrudgeOfferCard.vue'
import LoadingSpinner from '@/components/LoadingSpinner.vue'
import Modal from '@/components/Modal.vue'
import RevengeCandidateList from '@/components/RevengeCandidateList.vue'
import { Ban, RefreshCw, Swords } from '@lucide/vue'
import PendingTagCountdown from '@/components/PendingTagCountdown.vue'
import { useSafeTime } from '@/composables/useSafeTime'
import { useGameSignalR } from '@/composables/useSignalR'
import { useToast } from '@/composables/useToast'
import { useAssignmentStore, useGameStore, useTagStore } from '@/stores'
import { BadgeType, GameStatus, type RevengeCandidateDto } from '@/types'
import { BADGE_DISPLAY } from '@/utils/badges'
import { parseTimeSpan } from '@/utils/format'

const route = useRoute()
const router = useRouter()
const gameStore = useGameStore()
const assignmentStore = useAssignmentStore()
const tagStore = useTagStore()
const { t } = useI18n()

const gameId = computed(() => route.params.id as string)
const selectedConditionId = ref<string | null>(null)
const submitModalOpen = ref(false)
const rerollModalOpen = ref(false)
const revengeModalOpen = ref(false)
const abandonModalOpen = ref(false)
const pendingGrudgeAction = ref<'claim' | 'skip' | null>(null)
const { toast } = useToast()
const isReady = ref(false)
const safeTimeBlocks = computed(() => gameStore.currentGame?.safeTimeBlocks ?? [])
const { isInSafeTime: isSafeTimeActive } = useSafeTime(safeTimeBlocks)
const canRerollConditions = computed(() => {
  const assignment = assignmentStore.currentAssignment
  return (
    assignment !== null &&
    assignment.rerollsRemaining > 0 &&
    !isSafeTimeActive.value &&
    gameStore.currentGame?.status === GameStatus.Active &&
    !tagStore.isTagPending(tagStore.pendingOutgoingTag)
  )
})

const rerollsRemaining = computed(() => assignmentStore.currentAssignment?.rerollsRemaining ?? 0)

const cooldownAvailableAt = computed(() => {
  const availableAt = assignmentStore.nextAvailability?.availableAt
  if (!availableAt) return null
  // Add 30 seconds buffer to account for background service delay
  const bufferedTime = new Date(availableAt).getTime() + 5000
  return bufferedTime > Date.now() ? new Date(bufferedTime).toISOString() : null
})

/**
 * The pending revenge question. While it is open the backend reports the offer's
 * expiry as the next availability, so this state takes precedence over the plain
 * cooldown card. An offer without candidates has nothing to ask and falls back to it.
 */
const grudgeOffer = computed(() => {
  const offer = assignmentStore.nextAvailability?.grudgeOffer ?? null
  return offer && offer.candidates.length > 0 ? offer : null
})

// The offer itself carries no avatars, so each candidate is looked up in the game's
// player list; without a match the row falls back to the candidate's initial.
const grudgeCandidates = computed<RevengeCandidateDto[]>(() =>
  (grudgeOffer.value?.candidates ?? []).map((candidate) => ({
    ...candidate,
    avatarUrl:
      gameStore.gamePlayers.find((player) => player.playerId === candidate.id)?.avatarUrl ?? null,
  })),
)

const revengeTarget = computed(() => assignmentStore.currentAssignment?.revengeTarget ?? null)

const revengeCandidates = computed(() => assignmentStore.currentAssignment?.revengeCandidates ?? [])

/** Two or more outstanding taggers turn the switch into a choice. */
const hasRevengeChoice = computed(() => revengeCandidates.value.length > 1)

const canSwitchToRevenge = computed(
  () =>
    assignmentStore.currentAssignment?.canSwitchToRevenge === true &&
    (revengeTarget.value !== null || revengeCandidates.value.length > 0),
)

const revengeBonusPoints = computed(() => gameStore.currentGame?.revengeBonusPoints ?? null)

const pickedRevengeCandidateId = ref<string | null>(null)

/** The most recent tagger is picked until the hunter chooses someone else. */
const chosenRevengeCandidateId = computed(() => {
  if (!hasRevengeChoice.value) return null
  const stillOffered = revengeCandidates.value.some(
    (candidate) => candidate.id === pickedRevengeCandidateId.value,
  )
  return stillOffered ? pickedRevengeCandidateId.value : (revengeCandidates.value[0]?.id ?? null)
})

const revengeConfirmName = computed(() => {
  const chosen = revengeCandidates.value.find(
    (candidate) => candidate.id === chosenRevengeCandidateId.value,
  )
  return chosen?.displayName ?? revengeTarget.value?.displayName ?? ''
})

const switchToRevengeLabel = computed(() => {
  const points = revengeBonusPoints.value
  const hasBonus = points !== null && points > 0
  if (hasRevengeChoice.value) {
    // With a choice to make, the button stays generic and the modal carries it.
    return hasBonus
      ? t('assignment.revenge.switchGenericWithBonus', { points })
      : t('assignment.revenge.switchGeneric')
  }
  const name = revengeTarget.value?.displayName ?? ''
  return hasBonus
    ? t('assignment.revenge.switchWithBonus', { name, points })
    : t('assignment.revenge.switch', { name })
})

const revengeBadge = BADGE_DISPLAY[BadgeType.Revenge]

/**
 * When the hunter has a pending outgoing tag, compute when it auto-confirms:
 * submittedAt + confirmationTimeout + 5 seconds buffer.
 */
const pendingAvailableAt = computed(() => {
  const tag = tagStore.pendingOutgoingTag
  if (!tagStore.isTagPending(tag)) return null
  const timeout = gameStore.currentGame?.confirmationTimeout
  if (!timeout) return null
  const parts = parseTimeSpan(timeout)
  if (!parts) return null
  const timeoutMs = (parts.days * 24 * 60 + parts.hours * 60 + parts.minutes) * 60 * 1000
  const submittedMs = new Date(tag.submittedAt).getTime()
  if (Number.isNaN(submittedMs)) return null
  // Add 5 seconds buffer to account for background service delay
  return new Date(submittedMs + timeoutMs + 5000).toISOString()
})

useGameSignalR(gameId.value)

// Watch for assignment/pending tag changes from SignalR and refresh.
// Watch stable values (assignment id, pending tag reference) instead of the
// whole objects: refreshAssignment() re-fetches the assignment, and replacing
// currentAssignment with a new-but-identical object would re-trigger a watch
// on the object reference and loop forever.
watch(
  () => assignmentStore.currentAssignment?.id ?? null,
  () => {
    void refreshAssignment()
  },
)

watch(
  () => tagStore.pendingOutgoingTag,
  (newTag, oldTag) => {
    // Only refresh assignment when the tag is resolved (cleared), not when it's submitted
    if (oldTag && !newTag) {
      void refreshAssignment()
    }
  },
)

// Only fetch the player list while a revenge question is actually on screen.
watch(grudgeOffer, (offer) => {
  if (!offer || gameStore.gamePlayers.length > 0) return
  void gameStore.loadGamePlayers(gameId.value).catch(() => undefined)
})

onMounted(async () => {
  // Load all data in parallel so the template renders the correct state
  // directly instead of flashing through intermediate states.
  const [, , pendingTagResult] = await Promise.all([
    gameStore.loadGame(gameId.value),
    refreshAssignment(),
    tagStore.loadPendingOutgoingTag(gameId.value).catch(() => undefined),
  ])
  void pendingTagResult
  isReady.value = true
})

async function refreshAssignment() {
  try {
    const assignment = await assignmentStore.loadAssignment(gameId.value)
    if (!assignment) {
      await assignmentStore.loadNextAvailability(gameId.value)
    }
  } catch {
    // No active assignment — load the cooldown
    await assignmentStore.loadNextAvailability(gameId.value).catch(() => undefined)
  }
}

async function onAvailabilityExpired() {
  // The cooldown elapsed, or the revenge offer ran out and the backend claimed a
  // normal assignment. Just reload to get the new assignment.
  try {
    await refreshAssignment()
  } catch {
    // Assignment not ready yet — reload the cooldown so the timer keeps ticking
    await assignmentStore.loadNextAvailability(gameId.value).catch(() => undefined)
  }
}

async function onPendingTagExpired() {
  // The tag auto-confirmed — the backend should have processed it.
  // Just reload to get the new assignment or cooldown.
  tagStore.clearPendingOutgoingTag()

  try {
    await refreshAssignment()
  } catch {
    // Assignment not ready yet — fall back to the cooldown timer
    await assignmentStore.loadNextAvailability(gameId.value).catch(() => undefined)
  }
}

function selectCondition(conditionId: string) {
  selectedConditionId.value = conditionId
  submitModalOpen.value = true
}

async function onSubmitTag() {
  if (!assignmentStore.currentAssignment || !selectedConditionId.value) return
  try {
    await tagStore.submitTag(
      gameId.value,
      assignmentStore.currentAssignment.id,
      selectedConditionId.value,
    )
    submitModalOpen.value = false
    selectedConditionId.value = null
  } catch (err) {
    if (err instanceof Error) {
      toast(err.message, 'error')
    }
  }
}

async function onRerollConditions() {
  rerollModalOpen.value = false
  if (!canRerollConditions.value) return

  try {
    await assignmentStore.rerollConditions(gameId.value)
    toast(t('assignment.rerollSuccess'), 'success')
  } catch (err) {
    if (err instanceof Error) {
      toast(err.message, 'error')
    }
  }
}

async function onGrudgeClaim(targetPlayerId?: string) {
  if (pendingGrudgeAction.value) return
  pendingGrudgeAction.value = 'claim'

  try {
    await assignmentStore.claimRevenge(gameId.value, targetPlayerId)
  } catch (err) {
    if (err instanceof Error) {
      toast(err.message, 'error')
    }
  } finally {
    pendingGrudgeAction.value = null
  }
}

async function onGrudgeSkip() {
  if (pendingGrudgeAction.value) return
  pendingGrudgeAction.value = 'skip'

  try {
    await assignmentStore.claimNormal(gameId.value)
  } catch (err) {
    if (err instanceof Error) {
      toast(err.message, 'error')
    }
  } finally {
    pendingGrudgeAction.value = null
  }
}

async function onSwitchToRevenge() {
  revengeModalOpen.value = false
  if (!canSwitchToRevenge.value) return

  try {
    await assignmentStore.switchToRevenge(gameId.value, chosenRevengeCandidateId.value ?? undefined)
    toast(t('assignment.revenge.switchSuccess'), 'success')
  } catch (err) {
    if (err instanceof Error) {
      toast(err.message, 'error')
    }
  }
}

async function onAbandonAssignment() {
  abandonModalOpen.value = false
  try {
    await assignmentStore.abandonAssignment(gameId.value)
    toast(t('assignment.abandon.success'), 'success')
  } catch (err) {
    if (err instanceof Error) {
      toast(err.message, 'error')
    }
  }
}
</script>

<template>
  <section class="page-section assignment-page">
    <BackButton :label="$t('common.back')" @click="router.push(`/games/${gameId}`)" />
    <LoadingSpinner v-if="!isReady" />

    <div
      v-else-if="isSafeTimeActive && gameStore.currentGame?.status === GameStatus.Active"
      class="safe-time-message"
    >
      <h2>{{ $t('assignment.safeTimeActive.title') }}</h2>
      <p>{{ $t('assignment.safeTimeActive.message') }}</p>
    </div>

    <div v-else-if="pendingAvailableAt" class="empty">
      <PendingTagCountdown :available-at="pendingAvailableAt" @expired="onPendingTagExpired" />
    </div>

    <div v-else-if="assignmentStore.currentAssignment" class="assignment">
      <p class="eyebrow">
        {{ $t('assignment.eyebrow') }}
      </p>
      <div class="target-card">
        <div class="target-avatar">
          <img
            v-if="assignmentStore.currentAssignment.target.avatarUrl"
            :src="assignmentStore.currentAssignment.target.avatarUrl"
            :alt="assignmentStore.currentAssignment.target.displayName"
          />
          <span v-else>{{
            assignmentStore.currentAssignment.target.displayName.charAt(0).toUpperCase()
          }}</span>
        </div>
        <div>
          <div class="target-heading">
            <h1 class="target-name">
              {{ assignmentStore.currentAssignment.target.displayName }}
            </h1>
            <span v-if="assignmentStore.currentAssignment.isRevenge" class="revenge-chip">
              <component :is="revengeBadge.icon" :size="13" aria-hidden="true" />
              {{ $t(revengeBadge.labelKey) }}
            </span>
          </div>
          <p class="target-hint">
            {{ $t('assignment.hint') }}
          </p>
        </div>
      </div>

      <div v-if="canSwitchToRevenge" class="revenge-switch-action">
        <Button
          variant="ghost"
          class="revenge-switch"
          :disabled="assignmentStore.isLoading"
          @click="revengeModalOpen = true"
        >
          <span class="revenge-switch-label">
            <Swords :size="16" aria-hidden="true" />
            <span>{{ switchToRevengeLabel }}</span>
          </span>
        </Button>
      </div>

      <div class="conditions-section">
        <h2>{{ $t('assignment.conditions') }}</h2>
        <div class="conditions-list">
          <ConditionCard
            v-for="condition in assignmentStore.currentAssignment.conditions"
            :key="condition.id"
            :condition="condition"
            selectable
            :selected="selectedConditionId === condition.id"
            @select="selectCondition"
          />
        </div>
      </div>

      <Button variant="secondary" full-width @click="router.push(`/games/${gameId}/leaderboard`)">
        {{ $t('assignment.viewLeaderboard') }}
      </Button>

      <div class="reroll-action">
        <Button
          variant="secondary"
          full-width
          :loading="assignmentStore.isLoading"
          :disabled="!canRerollConditions"
          @click="rerollModalOpen = true"
        >
          <span class="reroll-label">
            <RefreshCw :size="18" />
            {{
              $t('assignment.rerollConditions', {
                count: rerollsRemaining,
              })
            }}
          </span>
        </Button>
      </div>

      <div class="abandon-action">
        <Button
          variant="secondary"
          full-width
          class="abandon-button"
          :disabled="assignmentStore.isLoading"
          @click="abandonModalOpen = true"
        >
          <span class="abandon-label">
            <Ban :size="18" />
            {{ $t('assignment.abandon.action') }}
          </span>
        </Button>
      </div>
    </div>

    <div v-else-if="grudgeOffer" class="grudge-state">
      <GrudgeOfferCard
        :candidates="grudgeCandidates"
        :expires-at="grudgeOffer.expiresAt"
        :bonus-points="revengeBonusPoints"
        :pending-action="pendingGrudgeAction"
        @claim="onGrudgeClaim"
        @skip="onGrudgeSkip"
        @expired="onAvailabilityExpired"
      />
    </div>

    <LoadingSpinner v-else-if="assignmentStore.isLoading" />
    <div v-else class="empty">
      <AssignmentCooldownTimer
        v-if="cooldownAvailableAt"
        :available-at="cooldownAvailableAt"
        @expired="onAvailabilityExpired"
      />
      <template v-else>
        <p>{{ $t('assignment.noAssignment') }}</p>
        <p v-if="gameStore.currentGame?.status !== GameStatus.Active" class="empty-hint">
          {{ $t('assignment.gameNotStarted') }}
        </p>
        <Button @click="router.push(`/games/${gameId}`)">
          {{ $t('common.backToGame') }}
        </Button>
      </template>
    </div>

    <Modal
      :open="submitModalOpen"
      :title="$t('assignment.confirmTag.title')"
      @close="submitModalOpen = false"
    >
      <p>{{ $t('assignment.confirmTag.message') }}</p>
      <template #footer>
        <Button variant="secondary" @click="submitModalOpen = false">
          {{ $t('common.cancel') }}
        </Button>
        <Button :loading="tagStore.isLoading" @click="onSubmitTag">
          {{ $t('assignment.confirmTag.submit') }}
        </Button>
      </template>
    </Modal>

    <Modal
      :open="rerollModalOpen"
      :title="$t('assignment.rerollConfirm.title')"
      @close="rerollModalOpen = false"
    >
      <p>
        {{
          $t('assignment.rerollConfirm.message', {
            count: rerollsRemaining,
          })
        }}
      </p>
      <template #footer>
        <Button variant="secondary" @click="rerollModalOpen = false">
          {{ $t('common.cancel') }}
        </Button>
        <Button :loading="assignmentStore.isLoading" @click="onRerollConditions">
          {{
            $t('assignment.rerollConditions', {
              count: rerollsRemaining,
            })
          }}
        </Button>
      </template>
    </Modal>

    <Modal
      :open="revengeModalOpen"
      :title="$t('assignment.revengeConfirm.title')"
      @close="revengeModalOpen = false"
    >
      <p>
        {{
          $t('assignment.revengeConfirm.message', {
            name: revengeConfirmName,
          })
        }}
      </p>
      <RevengeCandidateList
        v-if="hasRevengeChoice"
        class="revenge-candidates"
        :candidates="revengeCandidates"
        :selected-id="chosenRevengeCandidateId"
        @select="pickedRevengeCandidateId = $event"
      />
      <template #footer>
        <Button variant="secondary" @click="revengeModalOpen = false">
          {{ $t('common.cancel') }}
        </Button>
        <Button :loading="assignmentStore.isLoading" @click="onSwitchToRevenge">
          {{ $t('assignment.revengeConfirm.confirm') }}
        </Button>
      </template>
    </Modal>

    <Modal
      :open="abandonModalOpen"
      :title="$t('assignment.abandon.confirmTitle')"
      @close="abandonModalOpen = false"
    >
      <p>{{ $t('assignment.abandon.confirmMessage') }}</p>
      <template #footer>
        <Button variant="secondary" @click="abandonModalOpen = false">
          {{ $t('common.cancel') }}
        </Button>
        <Button variant="danger" :loading="assignmentStore.isLoading" @click="onAbandonAssignment">
          {{ $t('assignment.abandon.confirm') }}
        </Button>
      </template>
    </Modal>
  </section>
</template>

<style scoped>
/*
 * Rerolling is an infrequent, secondary action, so it must not sit right under
 * the leaderboard button. The page stretches to the viewport and the reroll
 * action takes the leftover space, which anchors it to the bottom of the screen
 * for short content while long condition lists simply scroll.
 */
.assignment-page {
  /* Sticky header plus the vertical padding of .app-content. Slightly generous
     so the page never gains a stray scrollbar on the smallest screens. */
  --page-chrome: 10.75rem;
  display: flex;
  flex-direction: column;
  min-height: calc(100vh - var(--page-chrome));
  min-height: calc(100dvh - var(--page-chrome));
}

.assignment {
  display: flex;
  flex-direction: column;
  flex: 1;
}

.reroll-action {
  /* Grows into the free space above it; padding keeps a gap when the
     conditions list is long enough to fill the screen. */
  margin-top: auto;
  padding-top: 2rem;
}

/* Button's slot wrapper is an inline span, so the icon and label sit on the
   text baseline and the icon drifts upward. Lay them out as one centered
   inline-flex unit instead. */
.reroll-label {
  align-items: center;
  display: inline-flex;
  gap: 0.5rem;
  justify-content: center;
}

.reroll-label svg {
  flex-shrink: 0;
}

/*
 * Abandoning is the escape hatch: a destructive but secondary action that sits
 * under the reroll action, quiet enough not to invite accidental taps.
 */
.abandon-action {
  padding-top: 0.75rem;
}

.abandon-button {
  border: 1px solid var(--danger);
  color: var(--danger);
}

.abandon-button:hover:not(:disabled) {
  background: var(--danger-bg);
}

.abandon-label {
  align-items: center;
  display: inline-flex;
  gap: 0.5rem;
  justify-content: center;
}

.abandon-label svg {
  flex-shrink: 0;
}

.target-card {
  align-items: center;
  background: linear-gradient(135deg, var(--primary) 0%, var(--primary-dark) 100%);
  border-radius: 1.25rem;
  box-shadow: 0 12px 32px rgba(23, 37, 84, 0.25);
  color: var(--text-inverse);
  display: flex;
  gap: 1rem;
  margin-bottom: 1.5rem;
  padding: 1.5rem;
}

.target-avatar {
  align-items: center;
  background: var(--text-inverse);
  border-radius: 50%;
  color: var(--primary-dark);
  display: flex;
  flex-shrink: 0;
  font-size: 1.5rem;
  font-weight: 700;
  height: 4rem;
  justify-content: center;
  overflow: hidden;
  width: 4rem;
}

.target-avatar img {
  height: 100%;
  object-fit: cover;
  width: 100%;
}

.target-name {
  font-size: 1.5rem;
  margin: 0;
}

/* The revenge chip sits with the name and wraps below it on narrow screens. */
.target-heading {
  align-items: center;
  display: flex;
  flex-wrap: wrap;
  gap: 0.5rem;
}

.revenge-chip {
  align-items: center;
  background: var(--primary-light);
  border-radius: var(--radius-full);
  /* Same readable primary shade as the leaderboard badge labels, so the small
     uppercase text keeps its contrast on the tinted pill in both themes. */
  color: var(--primary-hover);
  display: inline-flex;
  font-size: 0.6875rem;
  font-weight: 700;
  gap: 0.25rem;
  letter-spacing: 0.06em;
  padding: 0.1875rem 0.5rem;
  text-transform: uppercase;
}

/*
 * Switching to revenge re-targets the assignment, so the action belongs with the
 * target card. It stays a quiet text action: no fill and no border, so it never
 * reads as another condition card.
 */
.revenge-switch-action {
  margin-bottom: 1.5rem;
}

.revenge-switch.button {
  color: var(--text-secondary);
  font-size: 0.875rem;
  justify-content: flex-start;
  padding: 0.5rem 0.75rem;
  text-align: left;
  width: 100%;
}

.revenge-switch.button:hover:not(:disabled) {
  background: var(--surface-muted);
}

.revenge-switch-label {
  align-items: center;
  display: inline-flex;
  gap: 0.5rem;
}

.revenge-switch-label svg {
  color: var(--primary);
  flex-shrink: 0;
}

.grudge-state {
  padding: 1rem 0 2rem;
}

/* The pick sits between the one-way warning and the confirm button. */
.revenge-candidates {
  margin-top: 0.875rem;
}

.target-hint {
  margin: 0.25rem 0 0;
  opacity: 0.9;
}

.conditions-section {
  margin-bottom: 1.5rem;
}

.conditions-section h2 {
  font-size: 1.125rem;
  margin: 0 0 0.75rem;
}

.conditions-list {
  display: grid;
  gap: 0.75rem;
}

.submit-modal p {
  color: var(--text-muted);
  margin: 0 0 1rem;
}

.empty {
  color: var(--text-muted);
  padding: 2rem 0;
  text-align: center;
}

.safe-time-message {
  padding: 2rem 0;
  text-align: center;
}

.safe-time-message h2 {
  font-size: 1.25rem;
  margin: 0 0 0.75rem;
}

.safe-time-message p {
  color: var(--text-muted);
  margin: 0;
}

.empty p {
  margin: 0 0 1rem;
}

.empty-hint {
  color: var(--text-faint);
  font-size: 0.875rem;
}
</style>
