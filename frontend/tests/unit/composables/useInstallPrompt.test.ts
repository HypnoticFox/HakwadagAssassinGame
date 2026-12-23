import { describe, it, expect, beforeEach, afterEach, vi } from 'vitest'

const { authState } = vi.hoisted(() => ({
  authState: { isAuthenticated: false },
}))

vi.mock('@/stores', () => ({
  useAuthStore: () => authState,
}))

const DISMISS_KEY = 'hakwadag_install_prompt_dismissed_at'
const SHOW_DELAY_MS = 3000
const DAY_MS = 24 * 60 * 60 * 1000

const ANDROID_UA =
  'Mozilla/5.0 (Linux; Android 14; Pixel 8) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Mobile Safari/537.36'
const IPHONE_SAFARI_UA =
  'Mozilla/5.0 (iPhone; CPU iPhone OS 17_0 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/17.0 Mobile/15E148 Safari/604.1'
const DESKTOP_UA =
  'Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36'

interface EnvironmentOptions {
  userAgent?: string
  coarsePointer?: boolean
  standalone?: boolean
  iosStandalone?: boolean
}

function stubEnvironment({
  userAgent = ANDROID_UA,
  coarsePointer = true,
  standalone = false,
  iosStandalone = false,
}: EnvironmentOptions = {}) {
  vi.stubGlobal('navigator', {
    userAgent,
    platform: '',
    maxTouchPoints: 0,
    standalone: iosStandalone,
  })

  vi.stubGlobal('matchMedia', (query: string) => ({
    matches:
      query === '(pointer: coarse)'
        ? coarsePointer
        : query === '(display-mode: standalone)'
          ? standalone
          : false,
    media: query,
    addEventListener: vi.fn(),
    removeEventListener: vi.fn(),
  }))
}

/**
 * Loads a fresh module instance so module-level state (captured prompt,
 * dismissal) starts clean for every test.
 */
async function setup(options: EnvironmentOptions & { authenticated?: boolean } = {}) {
  stubEnvironment(options)
  authState.isAuthenticated = options.authenticated ?? true

  const { useInstallPrompt } = await import('@/composables/useInstallPrompt')
  return useInstallPrompt()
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
  authState.isAuthenticated = false
})

afterEach(() => {
  vi.useRealTimers()
  vi.unstubAllGlobals()
})

describe('useInstallPrompt', () => {
  it('shows the popup on mobile for a logged-in user once the prompt is captured', async () => {
    const { isVisible, canInstall } = await setup()

    fireBeforeInstallPrompt()
    vi.advanceTimersByTime(SHOW_DELAY_MS)

    expect(isVisible.value).toBe(true)
    expect(canInstall.value).toBe(true)
  })

  it('captures the event without prompting straight away', async () => {
    await setup()
    const { event, prompt } = fireBeforeInstallPrompt()

    expect(event.defaultPrevented).toBe(true)
    expect(prompt).not.toHaveBeenCalled()
  })

  it('waits a few seconds before showing the popup', async () => {
    const { isVisible } = await setup()

    fireBeforeInstallPrompt()

    expect(isVisible.value).toBe(false)
    vi.advanceTimersByTime(SHOW_DELAY_MS)
    expect(isVisible.value).toBe(true)
  })

  it('does not show when no install prompt was captured', async () => {
    const { isVisible } = await setup()

    vi.advanceTimersByTime(SHOW_DELAY_MS)

    expect(isVisible.value).toBe(false)
  })

  it('does not show when the user is not logged in', async () => {
    const { isVisible } = await setup({ authenticated: false })

    fireBeforeInstallPrompt()
    vi.advanceTimersByTime(SHOW_DELAY_MS)

    expect(isVisible.value).toBe(false)
  })

  it('does not show on desktop', async () => {
    const { isVisible } = await setup({ userAgent: DESKTOP_UA, coarsePointer: false })

    fireBeforeInstallPrompt()
    vi.advanceTimersByTime(SHOW_DELAY_MS)

    expect(isVisible.value).toBe(false)
  })

  it('does not show when the app already runs in standalone display mode', async () => {
    const { isVisible } = await setup({ standalone: true })

    fireBeforeInstallPrompt()
    vi.advanceTimersByTime(SHOW_DELAY_MS)

    expect(isVisible.value).toBe(false)
  })

  it('does not show when the app is installed on the iOS home screen', async () => {
    const { isVisible } = await setup({ userAgent: IPHONE_SAFARI_UA, iosStandalone: true })

    vi.advanceTimersByTime(SHOW_DELAY_MS)

    expect(isVisible.value).toBe(false)
  })

  it('does not show when the user dismissed it recently', async () => {
    localStorage.setItem(DISMISS_KEY, String(Date.now()))
    const { isVisible } = await setup()

    fireBeforeInstallPrompt()
    vi.advanceTimersByTime(SHOW_DELAY_MS)

    expect(isVisible.value).toBe(false)
  })

  it('shows again once the dismissal is older than a week', async () => {
    localStorage.setItem(DISMISS_KEY, String(Date.now() - 8 * DAY_MS))
    const { isVisible } = await setup()

    fireBeforeInstallPrompt()
    vi.advanceTimersByTime(SHOW_DELAY_MS)

    expect(isVisible.value).toBe(true)
  })

  it('shows manual instructions on iOS Safari, where no prompt event fires', async () => {
    const { isVisible, canInstall, isIos } = await setup({ userAgent: IPHONE_SAFARI_UA })

    vi.advanceTimersByTime(SHOW_DELAY_MS)

    expect(isIos).toBe(true)
    expect(canInstall.value).toBe(false)
    expect(isVisible.value).toBe(true)
  })

  it('installs through the captured prompt and respects an accepted userChoice', async () => {
    const { isVisible, install } = await setup()
    const { prompt } = fireBeforeInstallPrompt('accepted')

    const outcome = await install()

    expect(prompt).toHaveBeenCalledTimes(1)
    expect(outcome).toBe('accepted')
    expect(isVisible.value).toBe(false)
    expect(localStorage.getItem(DISMISS_KEY)).toBeNull()
  })

  it('treats a dismissed userChoice as a dismissal', async () => {
    const { isVisible, install } = await setup()
    const { prompt } = fireBeforeInstallPrompt('dismissed')

    const outcome = await install()

    expect(prompt).toHaveBeenCalledTimes(1)
    expect(outcome).toBe('dismissed')
    expect(isVisible.value).toBe(false)
    expect(localStorage.getItem(DISMISS_KEY)).not.toBeNull()
  })

  it('does nothing when install is called without a captured prompt', async () => {
    const { install } = await setup({ userAgent: IPHONE_SAFARI_UA })

    expect(await install()).toBeNull()
  })

  it('hides the popup when the user dismisses it and remembers that', async () => {
    const { isVisible, dismiss } = await setup()
    fireBeforeInstallPrompt()
    vi.advanceTimersByTime(SHOW_DELAY_MS)

    dismiss()

    expect(isVisible.value).toBe(false)
    expect(localStorage.getItem(DISMISS_KEY)).not.toBeNull()
  })

  it('hides the popup when the app gets installed outside our popup', async () => {
    const { isVisible } = await setup()
    fireBeforeInstallPrompt()
    vi.advanceTimersByTime(SHOW_DELAY_MS)

    window.dispatchEvent(new Event('appinstalled'))

    expect(isVisible.value).toBe(false)
  })
})
