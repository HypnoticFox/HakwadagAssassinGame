import enMessages from '../i18n/en.json'
import nlMessages from '../i18n/nl.json'

export type SupportedLocale = 'nl' | 'en'

export interface ConditionFragmentPayload {
  key: string
  params?: Record<string, string | number>
}

export interface PushNotificationPayload {
  key?: string
  params?: Record<string, string | number>
  conditions?: ConditionFragmentPayload[]
  title?: string
  body?: string
  url?: string
}

export interface NotificationContent {
  title: string
  body: string
}

type Catalog = typeof enMessages

const ISO_DATE_TIME = /^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}(?:\.\d+)?(?:Z|[+-]\d{2}:\d{2})$/i

export function resolveLocale(
  persistedLocale: unknown,
  navigatorLanguage?: string,
): SupportedLocale {
  if (isSupportedLocale(persistedLocale)) {
    return persistedLocale
  }

  const language = navigatorLanguage?.toLowerCase().split(/[-_]/, 1)[0]
  return language === 'en' || language === 'nl' ? language : 'nl'
}

export function buildNotification(
  payload: PushNotificationPayload | undefined,
  locale: SupportedLocale,
): NotificationContent {
  const catalog = locale === 'nl' ? nlMessages : enMessages
  const fallback = {
    title: payload?.title ?? catalog.serviceWorker.notificationTitle,
    body: payload?.body ?? catalog.serviceWorker.notificationBody,
  }

  if (!payload?.key) {
    return fallback
  }

  const title = getMessage(catalog, `${payload.key}.title`)
  const body = getMessage(catalog, `${payload.key}.body`)
  if (!title || !body) {
    return fallback
  }

  const conditions = payload.conditions
    ?.map((fragment) => localizeConditionFragment(fragment, catalog, locale))
    .join(getMessage(catalog, 'push.conditionsSeparator') ?? '; ')
  const params = formatParams(
    {
      ...payload.params,
      ...(conditions === undefined ? {} : { conditions }),
      ...(conditions === undefined || payload.params?.conditionsNl !== undefined
        ? {}
        : { conditionsNl: conditions }),
    },
    locale,
  )

  return {
    title: interpolate(title, params),
    body: interpolate(body, params),
  }
}

function localizeConditionFragment(
  fragment: ConditionFragmentPayload,
  catalog: Catalog,
  locale: SupportedLocale,
): string {
  const params = { ...fragment.params }
  if (fragment.key === 'condition.raw') {
    return String(params.text ?? '')
  }

  if (fragment.key === 'condition.duringAction' && typeof params.action === 'string') {
    params.action = getMessage(catalog, `condition.actions.${params.action}`) ?? params.action
  }

  const message = getMessage(catalog, fragment.key)
  if (!message) {
    return String(params.text ?? fragment.key)
  }

  return interpolate(message, formatParams(params, locale))
}

function getMessage(catalog: Catalog, path: string): string | undefined {
  let value: unknown = catalog
  for (const part of path.split('.')) {
    if (typeof value !== 'object' || value === null || !(part in value)) {
      return undefined
    }
    value = (value as Record<string, unknown>)[part]
  }
  return typeof value === 'string' ? value : undefined
}

function formatParams(
  params: Record<string, string | number | undefined>,
  locale: SupportedLocale,
): Record<string, string> {
  return Object.fromEntries(
    Object.entries(params).map(([key, value]) => [key, formatParam(value, locale)]),
  )
}

function formatParam(value: string | number | undefined, locale: SupportedLocale): string {
  if (value === undefined) {
    return ''
  }

  const text = String(value)
  if (!ISO_DATE_TIME.test(text)) {
    return text
  }

  const date = new Date(text)
  return Number.isNaN(date.getTime())
    ? text
    : new Intl.DateTimeFormat(locale, { dateStyle: 'medium', timeStyle: 'short' }).format(date)
}

function interpolate(template: string, params: Record<string, string>): string {
  return template.replace(
    /\{([A-Za-z0-9_]+)\}/g,
    (placeholder, key: string) => params[key] ?? placeholder,
  )
}

function isSupportedLocale(value: unknown): value is SupportedLocale {
  return value === 'nl' || value === 'en'
}
