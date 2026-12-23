import { createApp } from 'vue'
import { createPinia } from 'pinia'

import App from './App.vue'
import router from './router'
import { i18n } from './i18n'
import './assets/main.css'

const app = createApp(App)

const pinia = createPinia()
app.use(pinia)
app.use(router)
app.use(i18n)
app.mount('#app')

// Register the service worker ourselves instead of vite-plugin-pwa's injected
// script: a registration's script type (classic vs module) is fixed when it is
// first created, so re-registering with a new type never updates it. Devices
// that captured a broken registration (the dev worker failed to evaluate as a
// classic script) would keep it forever — heal by removing dead registrations
// before registering the correct one.
if ('serviceWorker' in navigator) {
  const scriptUrl = import.meta.env.DEV ? '/dev-sw.js?dev-sw' : '/sw.js'
  const scriptType = import.meta.env.DEV ? 'module' : 'classic'

  async function registerServiceWorker() {
    try {
      const existing = await navigator.serviceWorker.getRegistration('/')
      // A registration without any worker is broken (its script failed to
      // evaluate) and can only be fixed by unregistering it first.
      if (existing && !existing.active && !existing.installing && !existing.waiting) {
        await existing.unregister()
      }
      await navigator.serviceWorker.register(scriptUrl, {
        scope: '/',
        type: scriptType,
      })
    } catch {
      // Registration is best-effort: the app works without it.
    }
  }

  void registerServiceWorker()
}
