import { describe, it, expect, beforeEach, afterEach, vi } from 'vitest'

const DISMISS_KEY = 'hakwadag_install_prompt_dismissed_at'
const RAN_INSTALLED_KEY = 'hakwadag_ran_installed_at'
const SHOW_DELAY_MS = 3000
const DAY_MS = 24 * 60 * 60 * 1000

interface FakeMediaQueryList {
  matches: boolean
  media: string
  addEventListener: ReturnType<typeof vi.fn>
  removeEventListener: ReturnType<typeof vi.fn>
}

let standaloneQuery: FakeMediaQueryList | null = null
let standaloneListeners: Array<(event: Event) => void> = []

function stubStandaloneQuery(matches: boolean): FakeMediaQueryList {
  const listeners: Array<(event: Event) => void> = []
  const query: FakeMediaQueryList = {
    matches,
    media: '(display-mode: standalone)',
    addEventListener: vi.fn((type: string, listener: (event: Event) => void) => {
      if (type === 'change') listeners.push(listener)
    }),
    removeEventListener: vi.fn(),
  }
  standaloneQuery = query
  standaloneListeners = listeners
  return query
}

function setStandaloneAtRuntime(matches: boolean) {
  if (!standaloneQuery) throw new Error('Environment was not stubbed')
  standaloneQuery.matches = matches
  for (const listener of standaloneListeners) listener(new Event('change'))
}

const ANDROID_UA =
  'Mozilla/5.0 (Linux; Android 14; Pixel 8) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Mobile Safari/537.36'
const IPHONE_SAFARI_UA =
  'Mozilla/5.0 (iPhone; CPU iPhone OS 17_0 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/17.0 Mobile/15E148 Safari/604.1'
const IPHONE_CHROME_UA =
  'Mozilla/5.0 (iPhone; CPU iPhone OS 17_0 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) CriOS/120.0.6099.119 Mobile/15E148 Safari/604.1'
const ANDROID_FIREFOX_UA =
  'Mozilla/5.0 (Android 14; Mobile; rv:132.0) Gecko/132.0 Firefox/132.0'
const DESKTOP_UA =
  'Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36'

interface RelatedApp {
  platform?: string
  id?: string
  url?: string
}

interface EnvironmentOptions {
  userAgent?: string
  coarsePointer?: boolean
  standalone?: boolean
  iosStandalone?: boolean
  /** Omit to simulate a browser without `getInstalledRelatedApps`. */
  relatedApps?: RelatedApp[] | (() => Promise<RelatedApp[]>)
}

function stubEnvironment({
  userAgent = ANDROID_UA,
  coarsePointer = true,
  standalone = false,
  iosStandalone = false,
  relatedApps,
}: EnvironmentOptions = {}) {
  const navigatorStub: Record<string, unknown> = {
    userAgent,
    platform: '',
    maxTouchPoints: 0,
    standalone: iosStandalone,
  }
  if (relatedApps !== undefined) {
    navigatorStub.getInstalledRelatedApps =
      typeof relatedApps === 'function' ? vi.fn(relatedApps) : vi.fn(async () => relatedApps)
  }

  vi.stubGlobal('navigator', navigatorStub)

  const query = stubStandaloneQuery(standalone)

  vi.stubGlobal('matchMedia', (mediaQuery: string) => {
    if (mediaQuery === '(display-mode: standalone)') return query
    return {
      matches: mediaQuery === '(pointer: coarse)' ? coarsePointer : false,
      media: mediaQuery,
      addEventListener: vi.fn(),
      removeEventListener: vi.fn(),
    }
  })
}

/**
 * Loads a fresh module instance so module-level state (captured prompt,
 * dismissal) starts clean for every test. The module needs no auth store: the
 * popup is offered before the user logs in.
 */
async function setup(options: EnvironmentOptions = {}) {
  stubEnvironment(options)

  const { useInstallPrompt } = await import('@/composables/useInstallPrompt')
  return useInstallPrompt()
}

/** Lets the module-level installed-apps probe settle. */
async function flushPromises() {
  await Promise.resolve()
  await Promise.resolve()
  await Promise.resolve()
}

function fireBeforeInstallPrompt(outcome: 'accepted' | 'dismissed' = 'accepted') {
  const prompt = vi.fn().mockResolvedValue(undefined)
  const event = new Event('beforeinstallprompt', { cancelable: true })
  Object.assign(event, {
    prompt,
    userChoice: Promise.resolve({ outcome }),
    platforms: ['web'],
  })
  window.dispatchEvent(event)
  return { event, prompt }
}

beforeEach(() => {
  vi.clearAllMocks()
  vi.resetModules()
  vi.useFakeTimers()
  localStorage.clear()
})

afterEach(() => {
  vi.useRealTimers()
  vi.unstubAllGlobals()
})

describe('useInstallPrompt', () => {
  it('shows the popup on mobile once the prompt is captured', async () => {
    const { isBannerVisible, canInstall } = await setup()

    fireBeforeInstallPrompt()
    vi.advanceTimersByTime(SHOW_DELAY_MS)

    expect(isBannerVisible.value).toBe(true)
    expect(canInstall.value).toBe(true)
  })

  it('captures the event without prompting straight away', async () => {
    await setup()
    const { event, prompt } = fireBeforeInstallPrompt()

    expect(event.defaultPrevented).toBe(true)
    expect(prompt).not.toHaveBeenCalled()
  })

  it('waits a few seconds before showing the popup', async () => {
    const { isBannerVisible } = await setup()

    fireBeforeInstallPrompt()

    expect(isBannerVisible.value).toBe(false)
    vi.advanceTimersByTime(SHOW_DELAY_MS)
    expect(isBannerVisible.value).toBe(true)
  })

  it('does not show a moment before the delay has elapsed', async () => {
    const { isBannerVisible } = await setup()

    fireBeforeInstallPrompt()
    vi.advanceTimersByTime(SHOW_DELAY_MS - 1)

    expect(isBannerVisible.value).toBe(false)
  })

  it('does not show when no install prompt was captured', async () => {
    const { isBannerVisible } = await setup()

    vi.advanceTimersByTime(SHOW_DELAY_MS)

    expect(isBannerVisible.value).toBe(false)
  })

  it('shows the popup on the login screen, with no auth store involved', async () => {
    stubEnvironment()
    await import('@/composables/useInstallPrompt')

    // The delay belongs to the app load, so it elapses before any login.
    vi.advanceTimersByTime(SHOW_DELAY_MS)
    fireBeforeInstallPrompt()
    const { useInstallPrompt } = await import('@/composables/useInstallPrompt')

    expect(useInstallPrompt().isBannerVisible.value).toBe(true)
  })

  it('does not show on desktop', async () => {
    const { isBannerVisible } = await setup({ userAgent: DESKTOP_UA, coarsePointer: false })

    fireBeforeInstallPrompt()
    vi.advanceTimersByTime(SHOW_DELAY_MS)

    expect(isBannerVisible.value).toBe(false)
  })

  it('does not show when the app already runs in standalone display mode', async () => {
    const { isBannerVisible, isStandalone } = await setup({ standalone: true })

    fireBeforeInstallPrompt()
    vi.advanceTimersByTime(SHOW_DELAY_MS)

    expect(isStandalone.value).toBe(true)
    expect(isBannerVisible.value).toBe(false)
  })

  it('does not show when the app is installed on the iOS home screen', async () => {
    const { isBannerVisible } = await setup({ userAgent: IPHONE_SAFARI_UA, iosStandalone: true })

    vi.advanceTimersByTime(SHOW_DELAY_MS)

    expect(isBannerVisible.value).toBe(false)
  })

  it('does not show when the user dismissed it recently', async () => {
    localStorage.setItem(DISMISS_KEY, String(Date.now()))
    const { isBannerVisible } = await setup()

    fireBeforeInstallPrompt()
    vi.advanceTimersByTime(SHOW_DELAY_MS)

    expect(isBannerVisible.value).toBe(false)
  })

  it('shows again once the dismissal is older than a week', async () => {
    localStorage.setItem(DISMISS_KEY, String(Date.now() - 8 * DAY_MS))
    const { isBannerVisible } = await setup()

    fireBeforeInstallPrompt()
    vi.advanceTimersByTime(SHOW_DELAY_MS)

    expect(isBannerVisible.value).toBe(true)
  })

  it('shows manual instructions on iOS Safari, where no prompt event fires', async () => {
    const { isBannerVisible, canInstall, isIos } = await setup({ userAgent: IPHONE_SAFARI_UA })

    vi.advanceTimersByTime(SHOW_DELAY_MS)

    expect(isIos).toBe(true)
    expect(canInstall.value).toBe(false)
    expect(isBannerVisible.value).toBe(true)
  })

  it('offers the manual flow on every iOS browser, not just Safari', async () => {
    const { isBannerVisible, isMenuEntryVisible, isIos, isIosBrowser } = await setup({
      userAgent: IPHONE_CHROME_UA,
    })

    // One surface at a time: before the banner delay elapses, the menu entry shows.
    expect(isIos).toBe(false)
    expect(isIosBrowser).toBe(true)
    expect(isMenuEntryVisible.value).toBe(true)
    vi.advanceTimersByTime(SHOW_DELAY_MS)

    // After the delay the banner takes over the single install surface.
    expect(isMenuEntryVisible.value).toBe(false)
    expect(isBannerVisible.value).toBe(true)
  })

  it('offers the manual flow on Firefox for Android, where no prompt event fires', async () => {
    const { isBannerVisible, isMenuEntryVisible, canInstall, isFirefoxAndroid, isIosBrowser } =
      await setup({ userAgent: ANDROID_FIREFOX_UA })

    expect(canInstall.value).toBe(false)
    expect(isFirefoxAndroid).toBe(true)
    expect(isIosBrowser).toBe(false)

    // One surface at a time: before the banner delay elapses, the menu entry shows.
    expect(isMenuEntryVisible.value).toBe(true)
    vi.advanceTimersByTime(SHOW_DELAY_MS)

    // After the delay the banner takes over the single install surface.
    expect(isMenuEntryVisible.value).toBe(false)
    expect(isBannerVisible.value).toBe(true)
  })

  it('never offers the manual flow on a desktop browser', async () => {
    const { isMenuEntryVisible, isIos, isIosBrowser } = await setup({
      userAgent: DESKTOP_UA,
      coarsePointer: false,
    })

    expect(isIos).toBe(false)
    expect(isIosBrowser).toBe(false)
    expect(isMenuEntryVisible.value).toBe(false)
  })

  it('installs through the captured prompt and respects an accepted userChoice', async () => {
    const { isBannerVisible, install } = await setup()
    const { prompt } = fireBeforeInstallPrompt('accepted')

    const outcome = await install()

    expect(prompt).toHaveBeenCalledTimes(1)
    expect(outcome).toBe('accepted')
    expect(isBannerVisible.value).toBe(false)
    expect(localStorage.getItem(DISMISS_KEY)).toBeNull()
  })

  it('treats a dismissed userChoice as a dismissal', async () => {
    const { isBannerVisible, install } = await setup()
    const { prompt } = fireBeforeInstallPrompt('dismissed')

    const outcome = await install()

    expect(prompt).toHaveBeenCalledTimes(1)
    expect(outcome).toBe('dismissed')
    expect(isBannerVisible.value).toBe(false)
    expect(localStorage.getItem(DISMISS_KEY)).not.toBeNull()
  })

  it('does nothing when install is called without a captured prompt', async () => {
    const { install } = await setup({ userAgent: IPHONE_SAFARI_UA })

    expect(await install()).toBeNull()
  })

  it('hides the popup when the user dismisses it and remembers that', async () => {
    const { isBannerVisible, close } = await setup()
    fireBeforeInstallPrompt()
    vi.advanceTimersByTime(SHOW_DELAY_MS)

    close()

    expect(isBannerVisible.value).toBe(false)
    expect(localStorage.getItem(DISMISS_KEY)).not.toBeNull()
  })

  it('hides the popup when the app gets installed outside our popup', async () => {
    const { isBannerVisible } = await setup()
    fireBeforeInstallPrompt()
    vi.advanceTimersByTime(SHOW_DELAY_MS)

    window.dispatchEvent(new Event('appinstalled'))

    expect(isBannerVisible.value).toBe(false)
  })

  describe('menu entry', () => {
    it('offers the install once the browser prompt is captured', async () => {
      const { isMenuEntryVisible } = await setup()

      expect(isMenuEntryVisible.value).toBe(false)

      fireBeforeInstallPrompt()

      expect(isMenuEntryVisible.value).toBe(true)
    })

    it('offers the install on iOS Safari, where no prompt event fires', async () => {
      const { isMenuEntryVisible, isIos } = await setup({ userAgent: IPHONE_SAFARI_UA })

      expect(isIos).toBe(true)
      expect(isMenuEntryVisible.value).toBe(true)
    })

    it('offers the install on desktop, where the popup itself never appears', async () => {
      const { isMenuEntryVisible, isBannerVisible } = await setup({
        userAgent: DESKTOP_UA,
        coarsePointer: false,
      })

      fireBeforeInstallPrompt()
      vi.advanceTimersByTime(SHOW_DELAY_MS)

      expect(isBannerVisible.value).toBe(false)
      expect(isMenuEntryVisible.value).toBe(true)
    })

    it('offers the install straight away, before the banner delay elapses', async () => {
      const { isMenuEntryVisible } = await setup()

      fireBeforeInstallPrompt()

      expect(isMenuEntryVisible.value).toBe(true)
    })

    it('hides the entry when the app already runs in standalone display mode', async () => {
      const { isMenuEntryVisible } = await setup({ standalone: true })

      fireBeforeInstallPrompt()

      expect(isMenuEntryVisible.value).toBe(false)
    })

    it('hides the entry when the app is installed on the iOS home screen', async () => {
      const { isMenuEntryVisible } = await setup({
        userAgent: IPHONE_SAFARI_UA,
        iosStandalone: true,
      })

      expect(isMenuEntryVisible.value).toBe(false)
    })

    it('hides the entry when the app has run installed before', async () => {
      localStorage.setItem(RAN_INSTALLED_KEY, String(Date.now()))
      const { isMenuEntryVisible } = await setup({ userAgent: IPHONE_SAFARI_UA })

      expect(isMenuEntryVisible.value).toBe(false)
    })

    it('hides the entry when the banner was already offered and the app has run installed', async () => {
      localStorage.setItem(RAN_INSTALLED_KEY, String(Date.now()))
      const { isMenuEntryVisible, isBannerVisible } = await setup()

      fireBeforeInstallPrompt()
      vi.advanceTimersByTime(SHOW_DELAY_MS)

      expect(isMenuEntryVisible.value).toBe(false)
      expect(isBannerVisible.value).toBe(false)
    })

    it('remembers that the app ran installed in standalone mode', async () => {
      await setup({ standalone: true })

      expect(localStorage.getItem(RAN_INSTALLED_KEY)).not.toBeNull()
    })

    it('hides the entry when standalone mode starts at runtime', async () => {
      const { isMenuEntryVisible, isStandalone } = await setup()
      fireBeforeInstallPrompt()

      expect(isMenuEntryVisible.value).toBe(true)
      expect(isStandalone.value).toBe(false)

      setStandaloneAtRuntime(true)

      expect(isStandalone.value).toBe(true)
      expect(isMenuEntryVisible.value).toBe(false)
      expect(localStorage.getItem(RAN_INSTALLED_KEY)).not.toBeNull()
    })

    it('hides the entry once the app gets installed', async () => {
      const { isMenuEntryVisible } = await setup()
      fireBeforeInstallPrompt()

      window.dispatchEvent(new Event('appinstalled'))

      expect(isMenuEntryVisible.value).toBe(false)
    })

    it('opens the popup straight away, without waiting for the banner delay', async () => {
      const { isOpen, open } = await setup()
      fireBeforeInstallPrompt()

      open()

      expect(isOpen.value).toBe(true)
    })

    it('opens the popup even after the banner was dismissed', async () => {
      localStorage.setItem(DISMISS_KEY, String(Date.now()))
      const { isBannerVisible, isOpen, open } = await setup()
      fireBeforeInstallPrompt()
      vi.advanceTimersByTime(SHOW_DELAY_MS)

      open()

      expect(isBannerVisible.value).toBe(false)
      expect(isOpen.value).toBe(true)
    })

    it('opens the manual instructions on iOS, where there is no browser prompt', async () => {
      const { isOpen, canInstall, isIos, open } = await setup({ userAgent: IPHONE_SAFARI_UA })

      open()

      expect(isOpen.value).toBe(true)
      expect(canInstall.value).toBe(false)
      expect(isIos).toBe(true)
    })

    it('hides the entry while the popup is open, so there is one install ask at a time', async () => {
      const { isMenuEntryVisible, open } = await setup()
      fireBeforeInstallPrompt()

      open()

      expect(isMenuEntryVisible.value).toBe(false)
    })

    it('keeps the banner away while the popup was opened from the menu', async () => {
      const { isBannerVisible, open } = await setup()
      fireBeforeInstallPrompt()

      open()
      vi.advanceTimersByTime(SHOW_DELAY_MS)

      expect(isBannerVisible.value).toBe(false)
    })

    it('closes the popup and keeps offering the install after closing it', async () => {
      const { isOpen, isMenuEntryVisible, open, close } = await setup()
      fireBeforeInstallPrompt()
      open()

      close()

      expect(isOpen.value).toBe(false)
      expect(isMenuEntryVisible.value).toBe(true)
      expect(localStorage.getItem(DISMISS_KEY)).not.toBeNull()
    })

    it('installs through the captured prompt from the menu popup', async () => {
      const { isOpen, isMenuEntryVisible, install, open } = await setup()
      const { prompt } = fireBeforeInstallPrompt('accepted')
      open()

      const outcome = await install()

      expect(prompt).toHaveBeenCalledTimes(1)
      expect(outcome).toBe('accepted')
      expect(isOpen.value).toBe(false)
      expect(isMenuEntryVisible.value).toBe(false)
    })

    it('closes the popup when the app gets installed while it is open', async () => {
      const { isOpen, open } = await setup()
      fireBeforeInstallPrompt()
      open()

      window.dispatchEvent(new Event('appinstalled'))

      expect(isOpen.value).toBe(false)
    })
  })

  describe('installed related apps probe', () => {
    it('hides the install surfaces when the browser reports an installed webapp', async () => {
      const { isAvailable, isMenuEntryVisible } = await setup({
        relatedApps: [{ platform: 'webapp', id: '/', url: '/manifest.webmanifest' }],
      })
      fireBeforeInstallPrompt()
      await flushPromises()

      expect(isAvailable.value).toBe(false)
      expect(isMenuEntryVisible.value).toBe(false)
      expect(localStorage.getItem(RAN_INSTALLED_KEY)).not.toBeNull()
    })

    it('keeps offering the install when no related app is installed', async () => {
      const { isAvailable, isMenuEntryVisible } = await setup({ relatedApps: [] })
      fireBeforeInstallPrompt()
      await flushPromises()

      expect(isAvailable.value).toBe(true)
      expect(isMenuEntryVisible.value).toBe(true)
      expect(localStorage.getItem(RAN_INSTALLED_KEY)).toBeNull()
    })

    it('ignores a failing probe', async () => {
      const { isAvailable, isMenuEntryVisible } = await setup({
        relatedApps: () =>
          Promise.reject(new DOMException('no secure context', 'InvalidStateError')),
      })
      fireBeforeInstallPrompt()
      await flushPromises()

      expect(isAvailable.value).toBe(true)
      expect(isMenuEntryVisible.value).toBe(true)
      expect(localStorage.getItem(RAN_INSTALLED_KEY)).toBeNull()
    })

    it('does not fail when the browser lacks the API', async () => {
      const { isAvailable, isMenuEntryVisible } = await setup()
      fireBeforeInstallPrompt()
      await flushPromises()

      expect(isAvailable.value).toBe(true)
      expect(isMenuEntryVisible.value).toBe(true)
      expect(localStorage.getItem(RAN_INSTALLED_KEY)).toBeNull()
    })
  })

  describe('isPending', () => {
    it('is true while the banner could still appear', async () => {
      const { isPending } = await setup()

      fireBeforeInstallPrompt()

      expect(isPending.value).toBe(true)
    })

    it('stays true while the banner is on screen', async () => {
      const { isPending } = await setup()
      fireBeforeInstallPrompt()
      vi.advanceTimersByTime(SHOW_DELAY_MS)

      expect(isPending.value).toBe(true)
    })

    it('is false once the banner was dismissed', async () => {
      const { isPending, close } = await setup()
      fireBeforeInstallPrompt()
      vi.advanceTimersByTime(SHOW_DELAY_MS)

      close()

      expect(isPending.value).toBe(false)
    })

    it('is false when installing was never possible', async () => {
      const { isPending } = await setup()

      vi.advanceTimersByTime(SHOW_DELAY_MS)

      expect(isPending.value).toBe(false)
    })
  })
})
