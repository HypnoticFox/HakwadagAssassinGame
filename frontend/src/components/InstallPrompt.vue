<script setup lang="ts">
import {
  ChevronRight,
  Download,
  Ellipsis,
  EllipsisVertical,
  Share,
  Smartphone,
  SquarePlus,
} from '@lucide/vue'
import { ref } from 'vue'
import { useI18n } from 'vue-i18n'

import Button from '@/components/Button.vue'
import Modal from '@/components/Modal.vue'
import { useInstallPrompt } from '@/composables/useInstallPrompt'

const { t } = useI18n()
const { isOpen, canInstall, isIos, isIosBrowser, isFirefoxAndroid, install, close } =
  useInstallPrompt()

const isInstalling = ref(false)

async function onInstall() {
  isInstalling.value = true
  try {
    await install()
  } catch {
    // The browser refused to show its install prompt; stop asking for now.
    close()
  } finally {
    isInstalling.value = false
  }
}
</script>

<template>
  <Modal :open="isOpen" :title="t('installPrompt.title')" @close="close">
    <div class="install-prompt">
      <div class="install-prompt__icon">
        <Smartphone :size="28" aria-hidden="true" />
      </div>

      <p class="install-prompt__message">
        {{ t('installPrompt.message') }}
      </p>

      <template v-if="isIosBrowser || isFirefoxAndroid">
        <p class="install-prompt__steps-label">
          {{ t('installPrompt.instructions') }}
        </p>
      </template>

      <ol v-if="isIosBrowser" class="install-prompt__list">
        <li v-if="isIos" class="install-prompt__item">
          <Ellipsis :size="18" aria-hidden="true" />
          <span>{{ t('installPrompt.iosStepDots') }}</span>
        </li>
        <li class="install-prompt__item">
          <Share :size="18" aria-hidden="true" />
          <span>{{ t('installPrompt.iosStepShare') }}</span>
        </li>
        <li class="install-prompt__item">
          <SquarePlus :size="18" aria-hidden="true" />
          <span>{{ t('installPrompt.iosStepAdd') }}</span>
        </li>
      </ol>
      <ol v-else-if="isFirefoxAndroid" class="install-prompt__list">
        <li class="install-prompt__item">
          <EllipsisVertical :size="18" aria-hidden="true" />
          <span>{{ t('installPrompt.firefoxStepMenu') }}</span>
        </li>
        <li class="install-prompt__item">
          <ChevronRight :size="18" aria-hidden="true" />
          <span>{{ t('installPrompt.firefoxStepMore') }}</span>
        </li>
        <li class="install-prompt__item">
          <SquarePlus :size="18" aria-hidden="true" />
          <span>{{ t('installPrompt.firefoxStepAdd') }}</span>
        </li>
      </ol>
    </div>

    <template #footer>
      <div class="install-prompt__actions">
        <Button v-if="canInstall" :loading="isInstalling" full-width @click="onInstall">
          <span class="install-prompt__label">
            <Download :size="18" aria-hidden="true" />
            {{ t('installPrompt.install') }}
          </span>
        </Button>
        <Button v-else full-width @click="close">
          {{ t('installPrompt.gotIt') }}
        </Button>
        <Button v-if="canInstall" variant="secondary" full-width @click="close">
          {{ t('installPrompt.notNow') }}
        </Button>
      </div>
    </template>
  </Modal>
</template>

<style scoped>
.install-prompt {
  display: grid;
  gap: 1rem;
}

.install-prompt__icon {
  align-items: center;
  background: var(--primary-light);
  border-radius: var(--radius-full);
  color: var(--primary);
  display: flex;
  height: 3.5rem;
  justify-content: center;
  width: 3.5rem;
}

.install-prompt__message {
  color: var(--text-secondary);
  font-size: 0.9375rem;
  line-height: 1.5;
}

.install-prompt__steps-label {
  color: var(--text);
  font-size: 0.9375rem;
  font-weight: 600;
  margin: 0;
}

.install-prompt__list {
  display: grid;
  gap: 0.5rem;
  list-style: none;
  margin: 0;
  padding: 0;
}

.install-prompt__item {
  align-items: center;
  background: var(--surface-muted);
  border-radius: var(--radius);
  color: var(--text);
  display: flex;
  font-size: 0.9375rem;
  gap: 0.625rem;
  line-height: 1.4;
  padding: 0.625rem 0.75rem;
}

.install-prompt__item svg {
  color: var(--primary);
  flex-shrink: 0;
}

.install-prompt__actions {
  display: flex;
  flex-direction: column;
  gap: 0.5rem;
  width: 100%;
}

.install-prompt__label {
  align-items: center;
  display: inline-flex;
  gap: 0.5rem;
}
</style>
