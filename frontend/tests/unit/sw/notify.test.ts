import { describe, expect, it } from 'vitest'

import { buildNotification, resolveLocale } from '@/sw/notify'

describe('service worker notification localization', () => {
  it('prefers the persisted locale over the browser language', () => {
    expect(resolveLocale('en', 'nl-NL')).toBe('en')
  })

  it('maps the browser language and defaults unsupported languages to Dutch', () => {
    expect(resolveLocale(undefined, 'en-US')).toBe('en')
    expect(resolveLocale(undefined, 'nl-BE')).toBe('nl')
    expect(resolveLocale(undefined, 'fr-FR')).toBe('nl')
  })

  it('interpolates localized text and joins translated condition fragments', () => {
    const notification = buildNotification(
      {
        key: 'push.assignment',
        params: { target: 'Sam' },
        conditions: [
          { key: 'condition.alone' },
          { key: 'condition.duringAction', params: { action: 'walking' } },
          { key: 'condition.raw', params: { text: 'Bring a red scarf' } },
          { key: 'condition.duringAction', params: { action: 'airguitaring' } },
        ],
        title: 'New assignment',
        body: 'You have a new target: Sam.',
      },
      'nl',
    )

    expect(notification.title).toBe('Nieuwe opdracht')
    expect(notification.body).toBe(
      'Je hebt een nieuw doelwit: Sam. Voorwaarden: Doelwit is alleen; Terwijl het doelwit aan het wandelen is; Bring a red scarf; Terwijl het doelwit airguitaring.',
    )
  })

  it('formats ISO timestamps in the selected locale', () => {
    const timestamp = '2026-06-03T18:45:00+02:00'
    const notification = buildNotification(
      {
        key: 'push.safeTimeStartingSoon',
        params: { gameName: 'Night Game', startTime: timestamp },
        title: 'Safe time starting soon',
        body: `Safe time for Night Game starts at ${timestamp}.`,
      },
      'nl',
    )
    const expectedTime = new Intl.DateTimeFormat('nl', {
      dateStyle: 'medium',
      timeStyle: 'short',
    }).format(new Date(timestamp))
    const englishNotification = buildNotification(
      {
        key: 'push.safeTimeStartingSoon',
        params: { gameName: 'Night Game', startTime: timestamp },
        title: 'Safe time starting soon',
        body: `Safe time for Night Game starts at ${timestamp}.`,
      },
      'en',
    )
    const expectedEnglishTime = new Intl.DateTimeFormat('en', {
      dateStyle: 'medium',
      timeStyle: 'short',
    }).format(new Date(timestamp))

    expect(notification.body).toContain(expectedTime)
    expect(notification.body).not.toContain(timestamp)
    expect(englishNotification.body).toContain(expectedEnglishTime)
    expect(englishNotification.body).not.toContain(timestamp)
  })

  it('uses the backend fallback for unknown keyed and legacy payloads', () => {
    const unknownKey = buildNotification(
      {
        key: 'push.notInCatalog',
        title: 'English fallback title',
        body: 'English fallback body',
      },
      'nl',
    )
    const legacy = buildNotification({ title: 'Legacy title', body: 'Legacy body' }, 'en')

    expect(unknownKey).toEqual({
      title: 'English fallback title',
      body: 'English fallback body',
    })
    expect(legacy).toEqual({ title: 'Legacy title', body: 'Legacy body' })
  })
})
