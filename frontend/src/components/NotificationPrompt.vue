<script setup lang="ts">
import { BellRing } from '@lucide/vue'
import { onMounted, ref } from 'vue'
import { useI18n } from 'vue-i18n'

import Button from '@/components/Button.vue'
import { useNotificationPrompt } from '@/composables/useNotificationPrompt'
import { useToast } from '@/composables/useToast'

const { t } = useI18n()
const { isVisible, check, enable, dismiss, push } = useNotificationPrompt()
const { toast } = useToast()

const isEnabling = ref(false)

onMounted(() => {
  void check()
})

async function onEnable() {
  isEnabling.value = true
  try {
    const outcome = await enable()
    if (outcome === 'enabled') {
      toast(t('notificationPrompt.enabled'), 'success')
    } else if (outcome === 'denied') {
      toast(t('notificationPrompt.denied'), 'warning')
    } else {
      toast(push.error.value ?? t('notificationPrompt.failed'), 'error')
    }
  } finally {
    isEnabling.value = false
  }
}
</script>

<template>
  <Teleport to="body">
    <Transition name="notification-prompt">
      <aside
        v-if="isVisible"
        class="notification-prompt"
        role="region"
        :aria-label="t('notificationPrompt.title')"
        aria-live="polite"
      >
        <div class="notification-prompt__icon">
          <BellRing :size="22" aria-hidden="true" />
        </div>

        <div class="notification-prompt__body">
          <h2 class="notification-prompt__title">
            {{ t('notificationPrompt.title') }}
          </h2>
          <p class="notification-prompt__message">
            {{ t('notificationPrompt.message') }}
          </p>
          <div class="notification-prompt__actions">
            <Button :loading="isEnabling" @click="onEnable">
              {{ t('notificationPrompt.enable') }}
            </Button>
            <Button variant="ghost" :disabled="isEnabling" @click="dismiss">
              {{ t('notificationPrompt.notNow') }}
            </Button>
          </div>
        </div>
      </aside>
    </Transition>
  </Teleport>
</template>

<style scoped>
.notification-prompt {
  align-items: flex-start;
  background: var(--surface);
  border: 1px solid var(--border);
  border-radius: var(--radius-lg);
  bottom: calc(1rem + env(safe-area-inset-bottom, 0px));
  box-shadow: var(--shadow-lg);
  display: flex;
  gap: 0.875rem;
  left: 1rem;
  margin: 0 auto;
  max-width: 26rem;
  padding: 1rem;
  position: fixed;
  right: 1rem;
  /* Above the page, below the modal backdrop and toasts. */
  z-index: 60;
}

.notification-prompt__icon {
  align-items: center;
  background: var(--primary-light);
  border-radius: var(--radius-full);
  color: var(--primary);
  display: flex;
  flex-shrink: 0;
  height: 2.75rem;
  justify-content: center;
  width: 2.75rem;
}

.notification-prompt__body {
  display: grid;
  gap: 0.375rem;
  min-width: 0;
}

.notification-prompt__title {
  color: var(--text);
  font-size: 1rem;
}

.notification-prompt__message {
  color: var(--text-secondary);
  font-size: 0.875rem;
  line-height: 1.5;
}

.notification-prompt__actions {
  display: flex;
  flex-wrap: wrap;
  gap: 0.5rem;
  margin-top: 0.375rem;
}

.notification-prompt__actions :deep(.button) {
  flex: 1 1 auto;
}

.notification-prompt-enter-active,
.notification-prompt-leave-active {
  transition:
    opacity 0.25s ease,
    transform 0.25s ease;
}

.notification-prompt-enter-from,
.notification-prompt-leave-to {
  opacity: 0;
  transform: translateY(1rem);
}
</style>
