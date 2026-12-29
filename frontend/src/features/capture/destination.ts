type Permission = { mode: 'readwrite' }
export interface Destination extends FileSystemDirectoryHandle {
  queryPermission(options: Permission): Promise<PermissionState>
  requestPermission(options: Permission): Promise<PermissionState>
}

const browser = window as Window & {
  showDirectoryPicker?: (options: Permission & { startIn: 'documents' }) => Promise<Destination>
}
export const canChoose = typeof browser.showDirectoryPicker === 'function'

export function chooseDirectory() {
  return browser.showDirectoryPicker!({ mode: 'readwrite', startIn: 'documents' })
}

export async function permitted(directory: Destination) {
  const mode = { mode: 'readwrite' } as const
  return await directory.queryPermission(mode) === 'granted' ||
    await directory.requestPermission(mode) === 'granted'
}

// O navegador persiste somente a referência, separada por conta nesta origem.
// 'direta': pasta das notas; 'entradas': onde o navegador salva os comprovantes de entrada; 'opme': pasta ano | mês | paciente do OPME;
// 'opme-relatorios': onde ficam os relatórios de entrada e saída do Soul MV usados no OPME.
export type FolderKind = 'direta' | 'entradas' | 'opme' | 'opme-relatorios'
export async function destination(username: string, save?: Destination, kind: FolderKind = 'direta'): Promise<Destination | undefined> {
  const db = await new Promise<IDBDatabase>((resolve, reject) => {
    const open = indexedDB.open('fiora-captura', 1)
    open.onupgradeneeded = () => open.result.createObjectStore('pastas')
    open.onsuccess = () => resolve(open.result)
    open.onerror = open.onblocked = () => reject(new Error('IndexedDB indisponível'))
  })
  try {
    return await new Promise<Destination | undefined>((resolve, reject) => {
      const tx = db.transaction('pastas', save ? 'readwrite' : 'readonly')
      const store = tx.objectStore('pastas')
      const request = save ? store.put(save, kind + ':' + username) : store.get(kind + ':' + username)
      tx.oncomplete = () => resolve(save ?? request.result)
      tx.onabort = tx.onerror = () => reject(tx.error)
    })
  } finally { db.close() }
}
