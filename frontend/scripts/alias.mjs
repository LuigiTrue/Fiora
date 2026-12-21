// Os testes rodam no Node, sem o Vite: resolve o atalho "@/" e os imports sem extensão para os arquivos .ts de src.
import { existsSync } from 'node:fs'
import { registerHooks } from 'node:module'
import { fileURLToPath } from 'node:url'

const src = new URL('../src/', import.meta.url)
registerHooks({
  resolve(specifier, context, next) {
    const local = specifier.startsWith('@/') ? new URL(specifier.slice(2), src)
      : /^\.\.?\//.test(specifier) && context.parentURL?.startsWith(src.href) ? new URL(specifier, context.parentURL) : null
    const file = local && [local.href, local.href + '.ts'].find(href => /\.\w+$/.test(href) && existsSync(fileURLToPath(href)))
    return next(file ?? specifier, context)
  },
})
