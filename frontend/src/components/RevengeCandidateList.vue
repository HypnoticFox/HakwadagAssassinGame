<script setup lang="ts">
import { computed } from 'vue'
import { useI18n } from 'vue-i18n'
import { Check } from '@lucide/vue'

import type { RevengeCandidateDto } from '@/types'
import { formatRelativeTime } from '@/utils/format'

const { t } = useI18n()

const props = defineProps<{
  candidates: RevengeCandidateDto[]
  selectedId: string | null
}>()

const emit = defineEmits<{
  select: [candidateId: string]
}>()

/**
 * The muted line under each name. The compact relative time reads fine with
 * "ago" from a minute up ("2h ago"), but collapses anything fresher to
 * "just now", which gets its own phrasing instead.
 */
function recencyLabel(lastTaggedAt: string) {
  const now = new Date()
  const relative = formatRelativeTime(lastTaggedAt, t, now)
  if (!relative) return ''
  const elapsed = now.getTime() - new Date(lastTaggedAt).getTime()
  return elapsed < 60_000
    ? t('assignment.grudge.taggedJustNow')
    : t('assignment.grudge.taggedAgo', { time: relative })
}

const rows = computed(() =>
  props.candidates.map((candidate) => ({
    ...candidate,
    recency: recencyLabel(candidate.lastTaggedAt),
  })),
)
</script>

<template>
  <ul class="candidate-list" role="group" :aria-label="t('assignment.grudge.candidatesLabel')">
    <li v-for="candidate in rows" :key="candidate.id">
      <button
        type="button"
        class="candidate-row"
        :class="{ 'candidate-row--selected': candidate.id === selectedId }"
        :aria-pressed="candidate.id === selectedId"
        @click="emit('select', candidate.id)"
      >
        <span class="candidate-avatar">
          <img v-if="candidate.avatarUrl" :src="candidate.avatarUrl" alt="" />
          <span v-else>{{ candidate.displayName.charAt(0).toUpperCase() }}</span>
        </span>
        <span class="candidate-text">
          <span class="candidate-name">{{ candidate.displayName }}</span>
          <span v-if="candidate.recency" class="candidate-recency">
            {{ candidate.recency }}
          </span>
        </span>
        <Check
          v-if="candidate.id === selectedId"
          class="candidate-check"
          :size="18"
          aria-hidden="true"
        />
      </button>
    </li>
  </ul>
</template>

<style scoped>
/*
 * A compact single-select list: every row is a full-width tap target for a thumb,
 * and the picked row carries both colour and a check mark so the choice survives
 * a glance. The padding keeps the selected ring from being clipped by the list.
 */
.candidate-list {
  display: grid;
  gap: 0.5rem;
  list-style: none;
  margin: 0;
  padding: 0.1875rem;
  text-align: left;
  width: 100%;
}

.candidate-row {
  align-items: center;
  background: var(--surface);
  border: 1px solid var(--border);
  border-radius: var(--radius);
  color: var(--text);
  cursor: pointer;
  display: flex;
  font-family: inherit;
  gap: 0.75rem;
  min-height: 3.25rem;
  padding: 0.5rem 0.75rem;
  text-align: left;
  transition:
    border-color 0.15s ease,
    box-shadow 0.15s ease,
    background-color 0.15s ease;
  width: 100%;
}

.candidate-row:hover {
  border-color: var(--primary);
}

.candidate-row--selected {
  background: var(--primary-light);
  border-color: var(--primary);
  box-shadow: 0 0 0 3px var(--primary-ring);
}

.candidate-avatar {
  align-items: center;
  background: var(--primary);
  border-radius: 50%;
  color: var(--text-inverse);
  display: flex;
  flex-shrink: 0;
  font-size: 0.875rem;
  font-weight: 700;
  height: 2.25rem;
  justify-content: center;
  overflow: hidden;
  width: 2.25rem;
}

.candidate-avatar img {
  height: 100%;
  object-fit: cover;
  width: 100%;
}

.candidate-text {
  display: grid;
  gap: 0.125rem;
  min-width: 0;
}

.candidate-name {
  font-size: 0.9375rem;
  font-weight: 600;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}

/* When the tag happened is context for the choice, not the choice itself. */
.candidate-recency {
  color: var(--text-muted);
  font-size: 0.8125rem;
}

.candidate-check {
  color: var(--primary);
  flex-shrink: 0;
  margin-left: auto;
}
</style>
