import { StrictMode } from 'react'
import { createRoot } from 'react-dom/client'
import './styles/globals.css'

import { initializeAppearance } from './brand/appearance'

initializeAppearance()
const entry = import.meta.env.DEV && /^\/(?:dev\/)?design-system\/?$/.test(window.location.pathname)
  ? import('@/features/design-system/Terracota')
  : import('./App')

void entry.then(({ default: Page }) => {
  createRoot(document.getElementById('root')!).render(<StrictMode><Page /></StrictMode>)
})
