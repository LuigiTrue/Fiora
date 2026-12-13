import { execFileSync } from 'node:child_process'
import { mkdtempSync, readFileSync, rmSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { join } from 'node:path'
import { createServer } from 'vite'

// A chave só passa por um diretório temporário privado, fora da árvore servida pelo Vite.
function developmentCertificate() {
  const dir = mkdtempSync(join(tmpdir(), 'fiora-https-'))
  try {
    const pem = join(dir, 'localhost.pem')
    execFileSync('dotnet', ['dev-certs', 'https', '--export-path', pem, '--format', 'PEM', '--no-password'],
      { stdio: 'inherit' })
    return { cert: readFileSync(pem), key: readFileSync(join(dir, 'localhost.key')) }
  } finally {
    rmSync(dir, { recursive: true, force: true })
  }
}

const server = await createServer({
  cacheDir: 'node_modules/.vite-https',
  server: {
    host: 'localhost',
    port: 5174,
    strictPort: true,
    https: developmentCertificate(),
    proxy: {
      '/api': {
        target: 'http://localhost:5197',
        headers: { 'X-Forwarded-Proto': 'https' },
      },
    },
  },
})
await server.listen()
server.printUrls()
server.bindCLIShortcuts()
