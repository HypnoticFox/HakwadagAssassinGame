import { computed, ref, watch } from 'vue'

import { useAuthStore } from '@/stores'

export type InstallOutcome = 'accepted' | 'dismissed'

interface InstallChoice {
  outcome: InstallOutcome
  platform?: string
}

/**
 * `beforeinstallprompt` is not part of TypeScript's DOM lib, so describe the
 * parts we use. `prompt()` resolves with the choice in current browsers and
 * with `undefined` in older ones, which is why `userChoice` is preferred.
 */
interface BeforeInstallPromptEvent extends Event {
  readonly platforms?: string[]
  readonly userChoice?: Promise<InstallChoice>
  prompt(): Promise<InstallChoice | undefined>
}

/** An installed app reported by `navigator.getInstalledRelatedApps()`. */
interface RelatedApp {
  platform?: string
  id?: string
  url?: string
}

/** localStorage key holding the moment the user dismissed the popup. */
export const DISMISS_STORAGE_KEY = 'hakwadag_install_prompt_dismissed_at'

/** localStorage key marking that the app has run as an installed app. */
export const RAN_INSTALLED_STORAGE_KEY = 'hakwadag_ran_installed_at'

/** Ask again a week after a dismissal, so a single "not now" is not permanent. */
const DISMISS_TTL_MS = 7 * 24 * 60 * 60 * 1000

/** Wait a few seconds after login so the popup does not slam the user. */
export const SHOW_DELAY_MS = 3000

function isDismissalActive(): boolean {
  const stored = localStorage.getItem(DISMISS_STORAGE_KEY)
  if (!stored) return false
  const dismissedAt = Number(stored)
  if (!Number.isFinite(dismissedAt)) return false
  return Date.now() - dismissedAt < DISMISS_TTL_MS
}

function matchesMedia(query: string): boolean {
  return typeof window.matchMedia === 'function' && window.matchMedia(query).matches
}

function isMobileDevice(): boolean {
  return (
    matchesMedia('(pointer: coarse)') ||
    /Android|iPhone|iPad|iPod|Mobile/i.test(navigator.userAgent)
  )
}

function readIosStandalone(): boolean {
  return (navigator as Navigator & { standalone?: boolean }).standalone === true
}

/** iOS browsers are all WebKit, and since iOS 16.4 any of them can offer
 * "Add to Home Screen" from its own menu or the Share sheet. */
function isIosDevice(): boolean {
  const userAgent = navigator.userAgent
  return (
    /iPad|iPhone|iPod/.test(userAgent) ||
    // iPadOS reports itself as a Mac, but with a touch screen.
    (navigator.platform === 'MacIntel' && navigator.maxTouchPoints > 1)
  )
}

/** iOS Safari never fires `beforeinstallprompt`, so it needs manual instructions. */
function isIosSafari(): boolean {
  const userAgent = navigator.userAgent
  const isSafari =
    /Safari/.test(userAgent) && !/CriOS|FxiOS|EdgiOS|Chrome|Chromium|Android/.test(userAgent)
  return isIosDevice() && isSafari
}

/** Firefox on Android fires no `beforeinstallprompt` either, but its menu can
 * add a home-screen shortcut, so it needs the same kind of guidance. */
function isAndroidFirefox(): boolean {
  const userAgent = navigator.userAgent
  return /Android/.test(userAgent) && /Firefox/.test(userAgent)
}

// Module-level state: the popup is only mounted for logged-in users, while
// `beforeinstallprompt` can already fire while the login screen is showing.
let deferredPrompt: BeforeInstallPromptEvent | null = null
let standaloneMediaQuery: MediaQueryList | null = null
const canInstall = ref(false)
const isInstalled = ref(false)
const isStandalone = ref(false)
const hasRunInstalled = ref(readStoredMarker())
const isDismissed = ref(isDismissalActive())
const isDelayElapsed = ref(false)
const isOpenedFromMenu = ref(false)
let delayTimer: ReturnType<typeof setTimeout> | undefined

function readStoredMarker(): boolean {
  try {
    return localStorage.getItem(RAN_INSTALLED_STORAGE_KEY) !== null
  } catch {
    return false
  }
}

function markRunningInstalled() {
  hasRunInstalled.value = true
  try {
    localStorage.setItem(RAN_INSTALLED_STORAGE_KEY, String(Date.now()))
  } catch {
    // Storage can be unavailable (private mode); the in-memory flag still hides the entry.
  }
}

/**
 * Standalone mode is reactive so the install surfaces disappear as soon as
 * the app starts running installed, without a reload.
 */
function syncStandalone() {
  const matchesMediaQuery = standaloneMediaQuery
    ? standaloneMediaQuery.matches
    : matchesMedia('(display-mode: standalone)')
  const runningInstalled = matchesMediaQuery || readIosStandalone()
  isStandalone.value = runningInstalled
  if (runningInstalled) markRunningInstalled()
}

function handleBeforeInstallPrompt(event: Event) {
  // Suppress the browser's own install UI; we trigger the prompt from our popup.
  event.preventDefault()
  deferredPrompt = event as BeforeInstallPromptEvent
  canInstall.value = true
}

function handleAppInstalled() {
  deferredPrompt = null
  canInstall.value = false
  isInstalled.value = true
  markRunningInstalled()
  // Nothing left to install, so a popup opened from the menu has no use anymore.
  isOpenedFromMenu.value = false
}

/**
 * Android Chrome keeps a WebAPK's storage apart from the browser profile, so
 * neither standalone mode nor our localStorage marker can tell a normal tab
 * that the app is already installed. `getInstalledRelatedApps()` asks the
 * browser instead; the manifest's `related_applications` makes the WebAPK
 * show up there.
 */
async function probeInstalledRelatedApps(): Promise<void> {
  const getInstalledRelatedApps = (
    navigator as Navigator & { getInstalledRelatedApps?: () => Promise<RelatedApp[]> }
  ).getInstalledRelatedApps
  if (typeof getInstalledRelatedApps !== 'function') return

  try {
    const relatedApps = await getInstalledRelatedApps.call(navigator)
    if (relatedApps.some((app) => app.platform === 'webapp')) {
      isInstalled.value = true
      markRunningInstalled()
    }
  } catch {
    // Throws InvalidStateError outside a top-level secure context; ignore it.
  }
}

if (typeof window !== 'undefined') {
  if (typeof window.matchMedia === 'function') {
    standaloneMediaQuery = window.matchMedia('(display-mode: standalone)')
    standaloneMediaQuery.addEventListener?.('change', syncStandalone)
  }
  syncStandalone()
  window.addEventListener('beforeinstallprompt', handleBeforeInstallPrompt)
  window.addEventListener('appinstalled', handleAppInstalled)
  void probeInstalledRelatedApps()
}

export function useInstallPrompt() {
  const authStore = useAuthStore()
  const isMobile = isMobileDevice()
  const isIos = isIosSafari()
  const isIosBrowser = isIosDevice()
  const isFirefoxAndroid = isAndroidFirefox()

  /**
   * Installing is possible at all: the browser offered its install prompt, or
   * we guide iOS users by hand — every iOS browser can add the app to the
   * home screen, so the menu offers it on all of them. Firefox on Android
   * gets the same manual flow from its menu. A stored marker means
   * the app already ran installed — but it only works where the install and
   * the tab share storage. iOS home-screen web apps are partitioned from
   * Safari, and there is no API (no `getInstalledRelatedApps` on iOS) to
   * bridge that, so a Safari tab may keep offering install after the user
   * already installed.
   */
  const isAvailable = computed(
    () =>
      !isStandalone.value &&
      !hasRunInstalled.value &&
      !isInstalled.value &&
      (canInstall.value || isIosBrowser || isFirefoxAndroid),
  )

  /** Our own popup: mobile only, a few seconds after login, until dismissed. */
  const isBannerVisible = computed(
    () =>
      authStore.isAuthenticated &&
      isMobile &&
      !isDismissed.value &&
      isDelayElapsed.value &&
      // One install surface at a time: the menu already opened the popup.
      !isOpenedFromMenu.value &&
      isAvailable.value,
  )

  /** Both entry points share a single popup. */
  const isOpen = computed(() => isOpenedFromMenu.value || isBannerVisible.value)

  /** The menu entry steps aside while that popup is on screen. */
  const isMenuEntryVisible = computed(() => isAvailable.value && !isOpen.value)

  /**
   * True while the popup is open or may still appear on its own, so other
   * prompts can wait their turn instead of stacking up.
   */
  const isPending = computed(
    () => isOpen.value || (isAvailable.value && !isDismissed.value && !isDelayElapsed.value),
  )

  watch(
    () => authStore.isAuthenticated,
    (isAuthenticated) => {
      if (!isAuthenticated) return
      isDelayElapsed.value = false
      if (delayTimer) clearTimeout(delayTimer)
      delayTimer = setTimeout(() => {
        isDelayElapsed.value = true
      }, SHOW_DELAY_MS)
    },
    { immediate: true },
  )

  async function install(): Promise<InstallOutcome | null> {
    const promptEvent = deferredPrompt
    if (!promptEvent) return null

    // A captured event can only be prompted once, so drop it before prompting.
    deferredPrompt = null
    canInstall.value = false

    const promptResult = await promptEvent.prompt()
    const choice = promptEvent.userChoice ? await promptEvent.userChoice : promptResult
    const outcome = choice?.outcome ?? null

    if (outcome === 'accepted') {
      isInstalled.value = true
      markRunningInstalled()
    } else {
      dismiss()
    }
    isOpenedFromMenu.value = false

    return outcome
  }

  /** Opens the shared popup from the menu. */
  function open() {
    isOpenedFromMenu.value = true
  }

  /**
   * Closing the popup counts as having seen the ask, so the banner stays away
   * for a week. The menu entry keeps offering the install.
   */
  function close() {
    isOpenedFromMenu.value = false
    dismiss()
  }

  function dismiss() {
    isDismissed.value = true
    try {
      localStorage.setItem(DISMISS_STORAGE_KEY, String(Date.now()))
    } catch {
      // Storage can be unavailable (private mode); the in-memory flag still hides the entry.
    }
  }

  return {
    isStandalone,
    isAvailable,
    isBannerVisible,
    isMenuEntryVisible,
    isOpen,
    isPending,
    canInstall,
    isIos,
    isIosBrowser,
    isFirefoxAndroid,
    install,
    open,
    close,
  }
}
