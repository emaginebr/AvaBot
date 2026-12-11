// Feature 038: garante que o nome do provedor de pagamentos não aparece no código do frontend
// nem no build publicado. Varre src/ e, se existir, dist/. Sem dependências: só Node.
import { existsSync, readdirSync, readFileSync, statSync } from 'node:fs'
import { dirname, extname, join, relative, resolve } from 'node:path'
import { fileURLToPath } from 'node:url'

const root = resolve(dirname(fileURLToPath(import.meta.url)), '..')
const TARGETS = ['src', 'dist']
const EXTENSIONS = new Set(['.ts', '.tsx', '.js', '.css', '.html', '.json', '.map'])
const IGNORED_DIRS = new Set(['node_modules'])
// Montado em partes para que este arquivo não acuse a si mesmo se um dia entrar na varredura.
const PATTERN = new RegExp(['as', 'aas'].join(''), 'i')

const walk = (dir, files) => {
  for (const entry of readdirSync(dir, { withFileTypes: true })) {
    const full = join(dir, entry.name)
    if (entry.isDirectory()) {
      if (!IGNORED_DIRS.has(entry.name)) walk(full, files)
    } else if (entry.isFile() && EXTENSIONS.has(extname(entry.name).toLowerCase())) {
      files.push(full)
    }
  }
  return files
}

const findings = []
for (const target of TARGETS) {
  const dir = join(root, target)
  if (!existsSync(dir) || !statSync(dir).isDirectory()) continue
  for (const file of walk(dir, [])) {
    const lines = readFileSync(file, 'utf8').split(/\r?\n/)
    lines.forEach((line, index) => {
      if (PATTERN.test(line)) findings.push(`${relative(root, file).split('\\').join('/')}:${index + 1}`)
    })
  }
}

if (findings.length > 0) {
  console.error('Nome do provedor de pagamentos encontrado (o frontend deve ser neutro):')
  for (const finding of findings) console.error(`  ${finding}`)
  process.exit(1)
}

console.log('Neutralidade OK')
