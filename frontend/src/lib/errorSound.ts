import source from '@/assets/erro.mp3'

// Erros em sequência tocam uma vez só: na segunda, a piada irrita.
const quietPeriod = 30_000
let audio: HTMLAudioElement | undefined
let last = -Infinity

function play() {
  audio ??= new Audio(source)
  audio.volume = 0.6
  audio.currentTime = 0
  return audio.play()
}

export function playErrorSound() {
  const now = performance.now()
  if (now - last < quietPeriod) return
  last = now
  // O navegador recusa som antes do primeiro clique; o aviso escrito continua aparecendo.
  void play().catch(() => { last = -Infinity })
}

export function playLogoutSound() {
  void play().catch(() => {})
}
