import { beforeEach, describe, expect, it, vi } from 'vitest'
import { mount } from '@vue/test-utils'

import InstallPrompt from '@/components/InstallPrompt.vue'
import { withI18n } from '../helpers/i18n'

const { installState, mockInstall, mockClose } = vi.hoisted(() => ({
  installState: {
    installPrompt: null as null | {
      isOpen: { value: boolean }
      canInstall: { value: boolean }
      isIos: { value: boolean }
      isIosBrowser: { value: boolean }
      isFirefoxAndroid: { value: boolean }
    },
  },
  mockInstall: vi.fn(),
  mockClose: vi.fn(),
}))

vi.mock('@/composables/useInstallPrompt', async () => {
  const { ref } = await import('vue')
  const installPrompt = {
    isOpen: ref(false),
    canInstall: ref(false),
    isIos: ref(false),
    isIosBrowser: ref(false),
    isFirefoxAndroid: ref(false),
    install: mockInstall,
    close: mockClose,
  }
  installState.installPrompt = installPrompt
  return {
    useInstallPrompt: () => installPrompt,
  }
})

function installPrompt() {
  if (!installState.installPrompt) throw new Error('Install prompt mock was not initialised')
  return installState.installPrompt
}

function mountPrompt() {
  installPrompt().isOpen.value = true
  return mount(InstallPrompt, withI18n())
}

/** Step texts from the teleported modal, in render order. */
function stepTexts(): string[] {
  const modal = document.querySelector('.modal')
  if (!modal) throw new Error('Modal was not rendered')
  return Array.from(modal.querySelectorAll('.install-prompt__item span')).map(
    (step) => step.textContent?.trim() ?? '',
  )
}

function actionLabels(): string[] {
  const modal = document.querySelector('.modal')
  if (!modal) throw new Error('Modal was not rendered')
  return Array.from(modal.querySelectorAll('.install-prompt__actions button')).map(
    (button) => button.textContent?.trim() ?? '',
  )
}

beforeEach(() => {
  vi.clearAllMocks()
  installPrompt().isOpen.value = false
  installPrompt().canInstall.value = false
  installPrompt().isIos.value = false
  installPrompt().isIosBrowser.value = false
  installPrompt().isFirefoxAndroid.value = false
})

describe('InstallPrompt', () => {
  it('guides iOS Safari through dots, share and add-to-home-screen', () => {
    installPrompt().isIos.value = true
    installPrompt().isIosBrowser.value = true

    mountPrompt()

    expect(stepTexts()).toEqual([
      'Tap the dots next to the address bar',
      'Tap the share button',
      "Scroll down if needed and choose 'Add to Home Screen'",
    ])
  })

  it('guides other iOS browsers through share and add-to-home-screen, without the Safari dots step', () => {
    installPrompt().isIosBrowser.value = true

    mountPrompt()

    expect(stepTexts()).toEqual([
      'Tap the share button',
      "Scroll down if needed and choose 'Add to Home Screen'",
    ])
  })

  it('guides Firefox on Android through its menu and add-to-home-screen', () => {
    installPrompt().isFirefoxAndroid.value = true

    mountPrompt()

    expect(stepTexts()).toEqual([
      'Open the menu',
      "Tap 'More'",
      "Choose 'Add app to home screen'",
    ])
  })

  it('uses the native install button where the browser offers its prompt, with no manual steps', () => {
    installPrompt().canInstall.value = true

    mountPrompt()

    expect(stepTexts()).toEqual([])
    expect(actionLabels()).toEqual(['Install', 'Not now'])
    expect(mockClose).not.toHaveBeenCalled()
  })

  it('offers no steps where neither a prompt nor an iOS browser applies', () => {
    mountPrompt()

    expect(stepTexts()).toEqual([])
    expect(document.querySelector('.install-prompt__steps-label')).toBeNull()
    expect(actionLabels()).toEqual(['Got it'])
  })

  it('reports the native install outcome and closes the popup on accept', async () => {
    installPrompt().canInstall.value = true
    mockInstall.mockResolvedValue('accepted')

    const wrapper = mountPrompt()
    const installButton = Array.from(
      document.querySelectorAll('.install-prompt__actions button'),
    ).find((button) => button.textContent?.includes('Install'))
    expect(installButton).toBeDefined()
    ;(installButton as HTMLButtonElement).click()
    await vi.waitFor(() => expect(mockInstall).toHaveBeenCalledOnce())
    wrapper.unmount()
  })
})
