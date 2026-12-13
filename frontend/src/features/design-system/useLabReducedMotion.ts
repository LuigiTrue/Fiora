import { useSyncExternalStore } from 'react'

const motionPreference = window.matchMedia('(prefers-reduced-motion: reduce)')
function subscribeMotion(notify: () => void) {
  motionPreference.addEventListener('change', notify)
  return () => motionPreference.removeEventListener('change', notify)
}

export function useLabReducedMotion() {
  return useSyncExternalStore(subscribeMotion, () => motionPreference.matches)
}
