<script setup lang="ts">
import { Menu, Swords } from '@lucide/vue'
import { computed, onMounted, onUnmounted, ref, useTemplateRef, watch } from 'vue'
import { RouterLink, RouterView, useRouter } from 'vue-router'
import { useI18n } from 'vue-i18n'

import DevPlayerSwitcher from '@/components/DevPlayerSwitcher.vue'
import InstallPrompt from '@/components/InstallPrompt.vue'
import LanguageSwitcher from '@/components/LanguageSwitcher.vue'
import NotificationPrompt from '@/components/NotificationPrompt.vue'
import ThemeToggle from '@/components/ThemeToggle.vue'
import Toast from '@/components/Toast.vue'
import { useInstallPrompt } from '@/composables/useInstallPrompt'
import { usePendingTagRedirect } from '@/composables/usePendingTagRedirect'
import { usePushNotifications } from '@/composables/usePushNotifications'
import { useToast } from '@/composables/useToast'
import { useAuthStore, useGameStore } from '@/stores'
import { GameStatus } from '@/types'

const { t } = useI18n()
const authStore = useAuthStore()
const gameStore = useGameStore()
const router = useRouter()
const { checkPendingTags } = usePendingTagRedirect()
const installPrompt = useInstallPrompt()
// Top-level destructure: nested refs (e.g. `installPrompt.isMenuEntryVisible`)
// are NOT unwrapped in templates, so `v-if` on them is always truthy.
const { isMenuEntryVisible } = installPrompt
const push = usePushNotifications()
const { toast } = useToast()

const isNotificationEntryVisible = computed(
  () =>
    authStore.isAuthenticated &&
    installPrompt.isStandalone.value &&
    push.isSupported.value &&
    !push.isSubscribed.value,
)

async function enableNotifications() {
  closeMobileMenu()
  const ok = await push.registerSubscription()
  if (ok) {
    toast(t('notificationPrompt.enabled'), 'success')
  } else if (push.permission.value === 'denied') {
    toast(t('notificationPrompt.denied'), 'warning')
  } else {
    toast(push.error.value ?? t('notificationPrompt.failed'), 'error')
  }
}

const headerLink = computed(() => {
  if (!authStore.isAuthenticated) return '/'
  const unfinished = gameStore.recentGames.filter((g) => g.status !== GameStatus.Ended)
  return unfinished.length === 1 ? `/games/${unfinished[0].id}` : '/'
})

const isDev = import.meta.env.DEV
const isMobileMenuOpen = ref(false)
const mobileNavRef = useTemplateRef<HTMLElement>('mobileNav')

function toggleMobileMenu() {
  isMobileMenuOpen.value = !isMobileMenuOpen.value
}

function closeMobileMenu() {
  isMobileMenuOpen.value = false
}

function openInstallPrompt() {
  closeMobileMenu()
  installPrompt.open()
}

function onClickOutside(event: MouseEvent) {
  if (mobileNavRef.value && !mobileNavRef.value.contains(event.target as Node)) {
    isMobileMenuOpen.value = false
  }
}

function onEscape(event: KeyboardEvent) {
  if (event.key === 'Escape') {
    isMobileMenuOpen.value = false
  }
}

onMounted(() => {
  document.addEventListener('click', onClickOutside)
  document.addEventListener('keydown', onEscape)
})

// Check for pending tags whenever the player becomes authenticated.
// On a fresh page load (e.g. after dev player switch via location.reload()),
// authStore.token is set from localStorage but player is still null when
// onMounted fires — the router guard resolves it asynchronously via
// loadFromStorage(). A watch on isAuthenticated catches that delayed
// resolution, while still working when auth is already ready at mount.
watch(
  () => authStore.isAuthenticated,
  (isAuthed) => {
    if (isAuthed) {
      void gameStore.loadMyGames().then(() => void checkPendingTags())
    }
  },
  { immediate: true },
)

// Push subscriptions live on the device, so after login or an account switch
// re-register an existing subscription for the newly active player.
watch(
  () => [authStore.isAuthenticated, authStore.player?.id] as const,
  ([isAuthenticated, playerId]) => {
    if (isAuthenticated && playerId) {
      void push.syncSubscriptionAfterLogin()
    }
  },
  { immediate: true },
)

onUnmounted(() => {
  document.removeEventListener('click', onClickOutside)
  document.removeEventListener('keydown', onEscape)
})

async function logout() {
  await push.detachSubscription()
  authStore.logout()
  await router.push('/login')
  closeMobileMenu()
}
</script>

<template>
  <div class="app-shell">
    <header class="app-header">
      <div ref="mobileNav" class="mobile-nav">
        <button
          id="mobile-nav-toggle"
          type="button"
          class="mobile-nav__trigger"
          aria-controls="mobile-nav-menu"
          :aria-expanded="isMobileMenuOpen"
          :aria-label="isMobileMenuOpen ? t('app.nav.closeMenu') : t('app.nav.openMenu')"
          @click="toggleMobileMenu"
        >
          <Menu :size="24" />
        </button>
        <div
          v-if="isMobileMenuOpen"
          id="mobile-nav-menu"
          class="mobile-nav__menu"
          role="navigation"
          :aria-label="t('app.nav.mobileNavigation')"
        >
          <RouterLink
            v-if="authStore.isAuthenticated"
            class="mobile-nav__item"
            to="/"
            @click="closeMobileMenu"
          >
            {{ $t('app.nav.home') }}
          </RouterLink>
          <RouterLink
            v-if="!authStore.isAuthenticated"
            class="mobile-nav__item"
            to="/login"
            @click="closeMobileMenu"
          >
            {{ $t('app.nav.login') }}
          </RouterLink>
          <button
            v-if="isMenuEntryVisible"
            type="button"
            class="mobile-nav__item"
            @click="openInstallPrompt"
          >
            {{ $t('app.nav.installApp') }}
          </button>
          <button
            v-if="isNotificationEntryVisible"
            type="button"
            class="mobile-nav__item"
            @click="enableNotifications"
          >
            {{ $t('app.nav.enableNotifications') }}
          </button>
          <button
            v-if="authStore.isAuthenticated"
            type="button"
            class="mobile-nav__item"
            @click="logout"
          >
            {{ $t('app.nav.logout') }}
          </button>
        </div>
      </div>
      <RouterLink class="app-title" :to="headerLink">
        <Swords class="app-title__icon" :size="20" />
        {{ $t('app.name') }}
      </RouterLink>
      <div class="header-actions">
        <nav :aria-label="t('app.nav.mainNavigation')">
          <RouterLink v-if="authStore.isAuthenticated" to="/">
            {{ $t('app.nav.home') }}
          </RouterLink>
          <RouterLink v-if="!authStore.isAuthenticated" to="/login">
            {{ $t('app.nav.login') }}
          </RouterLink>
          <button
            v-if="authStore.isAuthenticated"
            type="button"
            class="logout-button"
            @click="logout"
          >
            {{ $t('app.nav.logout') }}
          </button>
          <ThemeToggle />
          <LanguageSwitcher />
        </nav>
      </div>
    </header>

    <main class="app-content">
      <RouterView v-slot="{ Component }">
        <Transition name="page" mode="out-in">
          <component :is="Component" />
        </Transition>
      </RouterView>
    </main>

    <DevPlayerSwitcher v-if="isDev" />
    <InstallPrompt />
    <NotificationPrompt />
    <Toast />
  </div>
</template>

<style>
.app-title__icon {
  color: currentColor;
  flex-shrink: 0;
  margin-right: 0.375rem;
}

.logout-button {
  align-items: center;
  background: transparent;
  border: 0;
  color: inherit;
  cursor: pointer;
  display: inline-flex;
  font: inherit;
  min-height: 2.75rem;
  padding: 0.75rem 0;
}

.logout-button:focus-visible {
  outline: 3px solid var(--focus);
  outline-offset: 2px;
}

.page-enter-active,
.page-leave-active {
  transition:
    opacity 0.2s ease,
    transform 0.2s ease;
}

.page-enter-from {
  opacity: 0;
  transform: translateX(0.25rem);
}

.page-leave-to {
  opacity: 0;
  transform: translateX(-0.25rem);
}
</style>

<style scoped>
.header-actions {
  align-items: center;
  display: flex;
  gap: 0.75rem;
}

.mobile-nav {
  display: none;
  position: relative;
}

.mobile-nav__trigger {
  align-items: center;
  background: transparent;
  border: 0;
  border-radius: var(--radius-sm);
  color: var(--text-inverse);
  cursor: pointer;
  display: inline-flex;
  justify-content: center;
  min-height: 2.75rem;
  min-width: 2.75rem;
  padding: 0.25rem;
  transition: background-color 0.15s ease;
}

.mobile-nav__trigger:hover {
  background: color-mix(in srgb, var(--text-inverse) 15%, transparent);
}

.mobile-nav__trigger:focus-visible {
  outline: 3px solid var(--focus);
  outline-offset: 2px;
}

.mobile-nav__menu {
  background: var(--surface);
  border: 2px solid var(--border-input);
  border-radius: 0 0 0.5rem 0;
  box-shadow: var(--shadow-lg);
  color: var(--text);
  display: flex;
  flex-direction: column;
  gap: 0.25rem;
  min-width: 12rem;
  padding: 0.5rem;
  position: fixed;
  left: 0;
  top: 4.25rem;
  z-index: 100;
}

.mobile-nav__item {
  align-items: center;
  background: transparent;
  border: 0;
  border-radius: var(--radius-sm);
  color: var(--text);
  cursor: pointer;
  display: flex;
  font: inherit;
  font-size: 0.9375rem;
  font-weight: 500;
  justify-content: flex-start;
  min-height: 2.75rem;
  padding: 0.75rem 1rem;
  text-align: left;
  text-decoration: none;
  transition: background-color 0.15s ease;
}

.mobile-nav__item:hover {
  background: var(--surface-muted);
}

.mobile-nav__item:focus-visible {
  outline: 3px solid var(--focus);
  outline-offset: 2px;
}

.mobile-nav__item.router-link-active {
  color: var(--primary);
}

@media (max-width: 480px) {
  .mobile-nav {
    display: block;
  }
}
</style>
