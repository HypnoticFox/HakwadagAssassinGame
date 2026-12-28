<script setup lang="ts">
import { computed, onMounted, onUnmounted, ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { Swords, Timer } from '@lucide/vue'

import Button from '@/components/Button.vue'
import RevengeCandidateList from '@/components/RevengeCandidateList.vue'
import type { RevengeCandidateDto } from '@/types'

const { t } = useI18n()

const props = defineProps<{
  /** Who tagged the hunter, most recent first. */
  candidates: RevengeCandidateDto[]
  expiresAt: string
  bonusPoints?: number | null
  /** Which of the two answers is in flight, so only that button shows a spinner. */
  pendingAction?: 'claim' | 'skip' | null
}>()

const emit = defineEmits<{
  /** Carries the picked candidate when there is a choice to make. */
  claim: [targetPlayerId?: string]
  skip: []
  expired: []
}>()

/** One tagger is a plain question; two or more turn it into a choice. */
const hasChoice = computed(() => props.candidates.length > 1)
const tagger = computed(() => props.candidates[0] ?? null)

const pickedId = ref<string | null>(null)

/** The most recent tagger is picked until the hunter chooses someone else. */
const selectedId = computed(() => {
  if (!hasChoice.value) return null
  const stillOffered = props.candidates.some((candidate) => candidate.id === pickedId.value)
  return stillOffered ? pickedId.value : (props.candidates[0]?.id ?? null)
})

const claimName = computed(() => {
  const claimed =
    props.candidates.find((candidate) => candidate.id === selectedId.value) ?? tagger.value
  return claimed?.displayName ?? ''
})

function onClaim() {
  // A single tagger needs no target: the backend already knows who it is.
  if (selectedId.value === null) {
    emit('claim')
    return
  }
  emit('claim', selectedId.value)
}

const now = ref(Date.now())
let timerId: number | null = null
let expiredFor: string | null = null

const remainingSeconds = computed(() => {
  const target = new Date(props.expiresAt).getTime()
  if (Number.isNaN(target)) return 0
  return Math.max(0, Math.floor((target - now.value) / 1000))
})

/**
 * An offer runs in hours, so the countdown reads in hours and minutes and only
 * drops to minutes and seconds in the final hour.
 */
const remainingTime = computed(() => {
  const total = remainingSeconds.value
  const hours = Math.floor(total / 3600)
  const minutes = Math.floor((total % 3600) / 60)
  const seconds = total % 60
  if (hours > 0) return t('assignment.grudge.time.hours', { hours, minutes })
  if (minutes > 0) return t('assignment.grudge.time.minutes', { minutes, seconds })
  return t('assignment.grudge.time.seconds', { seconds })
})

const hasBonus = computed(() => typeof props.bonusPoints === 'number' && props.bonusPoints > 0)

function emitExpired() {
  // Once per deadline: the parent reloads, and a reload that returns the same
  // offer must not start a refresh loop.
  if (expiredFor === props.expiresAt) return
  expiredFor = props.expiresAt
  emit('expired')
}

function tick() {
  now.value = Date.now()
  if (remainingSeconds.value === 0) {
    stopTimer()
    emitExpired()
  }
}

function startTimer() {
  stopTimer()
  now.value = Date.now()
  if (remainingSeconds.value === 0) {
    emitExpired()
    return
  }
  timerId = window.setInterval(tick, 1000)
}

function stopTimer() {
  if (timerId !== null) {
    window.clearInterval(timerId)
    timerId = null
  }
}

watch(
  () => props.expiresAt,
  () => startTimer(),
)

onMounted(startTimer)
onUnmounted(stopTimer)
</script>

<template>
  <article class="grudge-card">
    <span class="grudge-icon" aria-hidden="true">
      <Swords :size="22" />
    </span>
    <p class="eyebrow">{{ $t('assignment.grudge.eyebrow') }}</p>

    <div v-if="!hasChoice && tagger" class="grudge-tagger">
      <div class="grudge-avatar">
        <img v-if="tagger.avatarUrl" :src="tagger.avatarUrl" :alt="tagger.displayName" />
        <span v-else>{{ tagger.displayName.charAt(0).toUpperCase() }}</span>
      </div>
      <p class="grudge-tagged">
        {{ $t('assignment.grudge.tagged', { name: tagger.displayName }) }}
      </p>
    </div>

    <h1 class="grudge-question">
      {{ hasChoice ? $t('assignment.grudge.questionChoice') : $t('assignment.grudge.question') }}
    </h1>

    <RevengeCandidateList
      v-if="hasChoice"
      class="grudge-candidates"
      :candidates="candidates"
      :selected-id="selectedId"
      @select="pickedId = $event"
    />

    <p class="grudge-bonus">
      {{
        hasBonus
          ? $t('assignment.grudge.bonus', { points: bonusPoints })
          : $t('assignment.grudge.bonusGeneric')
      }}
    </p>

    <div class="grudge-actions">
      <Button
        size="large"
        full-width
        :loading="pendingAction === 'claim'"
        :disabled="pendingAction === 'skip'"
        @click="onClaim"
      >
        {{ $t('assignment.grudge.claim', { name: claimName }) }}
      </Button>
      <Button
        variant="secondary"
        full-width
        :loading="pendingAction === 'skip'"
        :disabled="pendingAction === 'claim'"
        @click="emit('skip')"
      >
        {{ $t('assignment.grudge.skip') }}
      </Button>
    </div>

    <p class="grudge-expiry" role="timer" aria-live="polite">
      <span class="grudge-expiry-icon" aria-hidden="true">
        <Timer :size="15" />
      </span>
      <span>{{ $t('assignment.grudge.expiresIn', { time: remainingTime }) }}</span>
    </p>
  </article>
</template>

<style scoped>
/*
 * The revenge question replaces the plain cooldown card, so it carries more
 * weight: a primary band on top, the tagger front and centre, and the two
 * answers stacked full width for thumbs.
 */
.grudge-card {
  align-items: center;
  background: var(--surface);
  border: 1px solid var(--border);
  border-radius: var(--radius-xl);
  box-shadow: var(--shadow);
  display: flex;
  flex-direction: column;
  margin: 0 auto;
  max-width: 26rem;
  overflow: hidden;
  padding: 2rem 1.25rem 1.25rem;
  position: relative;
  text-align: center;
  width: 100%;
}

.grudge-card::before {
  background: linear-gradient(90deg, var(--primary) 0%, var(--primary-dark) 100%);
  content: '';
  height: 0.25rem;
  inset: 0 0 auto;
  position: absolute;
}

.grudge-icon {
  align-items: center;
  background: var(--primary-light);
  border-radius: 50%;
  color: var(--primary);
  display: inline-flex;
  height: 2.75rem;
  justify-content: center;
  margin-bottom: 0.5rem;
  width: 2.75rem;
}

.grudge-tagger {
  align-items: center;
  display: flex;
  gap: 0.625rem;
  justify-content: center;
  margin-top: 0.75rem;
}

.grudge-avatar {
  align-items: center;
  background: var(--primary);
  border-radius: 50%;
  color: var(--text-inverse);
  display: flex;
  flex-shrink: 0;
  font-size: 1rem;
  font-weight: 700;
  height: 2.5rem;
  justify-content: center;
  overflow: hidden;
  width: 2.5rem;
}

.grudge-avatar img {
  height: 100%;
  object-fit: cover;
  width: 100%;
}

.grudge-tagged {
  color: var(--text);
  font-size: 1rem;
  font-weight: 600;
  margin: 0;
}

.grudge-question {
  font-size: 1.625rem;
  margin: 0.5rem 0 0;
}

/* The pick sits right under the question, inside the same card as the answers. */
.grudge-candidates {
  margin-top: 0.75rem;
}

.grudge-bonus {
  color: var(--text-muted);
  font-size: 0.9375rem;
  margin: 0.25rem 0 0;
}

.grudge-actions {
  display: grid;
  gap: 0.625rem;
  margin-top: 1.25rem;
  width: 100%;
}

/* The deadline is context, not the decision: keep it to a quiet footnote. */
.grudge-expiry {
  align-items: flex-start;
  color: var(--text-muted);
  display: flex;
  font-size: 0.8125rem;
  gap: 0.375rem;
  justify-content: center;
  margin: 1rem 0 0;
}

.grudge-expiry-icon {
  display: inline-flex;
  flex-shrink: 0;
  margin-top: 0.0625rem;
}
</style>
