/// <reference lib="webworker" />

import { clientsClaim } from 'workbox-core'
import { precacheAndRoute } from 'workbox-precaching'
import { registerRoute } from 'workbox-routing'
import { StaleWhileRevalidate } from 'workbox-strategies'
import { buildNotification, resolveLocale, type PushNotificationPayload } from './sw/notify'
import { persistLocale, readPersistedLocale } from './sw/localeStore'

declare const self: ServiceWorkerGlobalScope

// In dev builds the plugin does not inject a precache manifest, and
// precacheAndRoute(undefined) throws while evaluating the service worker.
precacheAndRoute(self.__WB_MANIFEST ?? [])
clientsClaim()

registerRoute(
  ({ request }) => request.destination === 'document',
  new StaleWhileRevalidate({ cacheName: 'hakwadag-pages' }),
)

self.addEventListener('message', (event) => {
  const data = event.data as { type?: string; locale?: unknown } | undefined
  if (data?.type !== 'locale' || (data.locale !== 'nl' && data.locale !== 'en')) {
    return
  }

  event.waitUntil(persistLocale(data.locale).catch(() => undefined))
})

self.addEventListener('push', (event) => {
  const data = event.data?.json() as PushNotificationPayload | undefined

  event.waitUntil(
    (async () => {
      const persistedLocale = await readPersistedLocale()
      const locale = resolveLocale(persistedLocale, self.navigator.language)
      const notification = buildNotification(data, locale)
      await self.registration.showNotification(notification.title, {
        body: notification.body,
        icon: '/icons/icon.svg',
        badge: '/icons/icon.svg',
        data: { url: data?.url ?? '/' },
      })
    })(),
  )
})

self.addEventListener('notificationclick', (event) => {
  event.notification.close()
  const url = (event.notification.data as { url?: string } | undefined)?.url ?? '/'

  event.waitUntil(self.clients.openWindow(url))
})
