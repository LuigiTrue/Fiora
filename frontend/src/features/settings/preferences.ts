import { useSyncExternalStore } from 'react'

const eventName = 'fv-settings-change'
function subscribe(listener: () => void) {
  window.addEventListener(eventName, listener)
  window.addEventListener('storage', listener)
  return () => {
    window.removeEventListener(eventName, listener)
    window.removeEventListener('storage', listener)
  }
}

export function preferenceKey(username: string, section: string) {
  return 'fiora-vital.settings.v1.' + encodeURIComponent(username) + '/' + section
}
function snapshot(key: string) {
  try { return localStorage.getItem(key) } catch { return null }
}
export function usePreference(key: string) {
  return useSyncExternalStore(subscribe, () => snapshot(key))
}
export function readObject<T>(raw: string | null, fallback: T): T {
  try {
    const value = raw && JSON.parse(raw)
    return value && typeof value === 'object' && !Array.isArray(value) ? { ...fallback, ...value } : fallback
  } catch { return fallback }
}
export function savePreference(key: string, value: unknown) {
  localStorage.setItem(key, JSON.stringify(value))
  window.dispatchEvent(new Event(eventName))
}

export type Profile = { name: string; photo: string; job: string }
export function useProfile(username: string, name: string): Profile {
  const empty = { name: name.trim() || username, photo: '', job: '' }
  const stored = readObject(usePreference(preferenceKey(username, 'profile')), empty)
  return {
    name: typeof stored.name === 'string' && stored.name.trim() ? stored.name : empty.name,
    job: typeof stored.job === 'string' ? stored.job : '',
    photo: typeof stored.photo === 'string' && stored.photo.startsWith('data:image/jpeg;base64,') ? stored.photo : '',
  }
}
