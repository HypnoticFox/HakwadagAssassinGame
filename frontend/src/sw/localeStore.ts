import type { SupportedLocale } from './notify'

const DATABASE_NAME = 'hakwadag-sw-settings'
const STORE_NAME = 'settings'
const LOCALE_KEY = 'locale'

function openDatabase(): Promise<IDBDatabase> {
  return new Promise((resolve, reject) => {
    const request = indexedDB.open(DATABASE_NAME, 1)
    request.onupgradeneeded = () => request.result.createObjectStore(STORE_NAME)
    request.onsuccess = () => resolve(request.result)
    request.onerror = () => reject(request.error)
  })
}

export async function persistLocale(locale: SupportedLocale): Promise<void> {
  const database = await openDatabase()
  try {
    await new Promise<void>((resolve, reject) => {
      const transaction = database.transaction(STORE_NAME, 'readwrite')
      transaction.objectStore(STORE_NAME).put(locale, LOCALE_KEY)
      transaction.oncomplete = () => resolve()
      transaction.onerror = () => reject(transaction.error)
      transaction.onabort = () => reject(transaction.error)
    })
  } finally {
    database.close()
  }
}

export async function readPersistedLocale(): Promise<unknown> {
  let database: IDBDatabase | undefined
  try {
    database = await openDatabase()
    return await new Promise((resolve, reject) => {
      const request = database!.transaction(STORE_NAME).objectStore(STORE_NAME).get(LOCALE_KEY)
      request.onsuccess = () => resolve(request.result)
      request.onerror = () => reject(request.error)
    })
  } catch {
    return undefined
  } finally {
    database?.close()
  }
}
