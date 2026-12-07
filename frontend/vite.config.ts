import { defineConfig, type Plugin } from 'vite'
import react from '@vitejs/plugin-react'
import tailwindcss from '@tailwindcss/vite'

/**
 * Homologação (VITE_APP_ENV=homolog, feature 024): pede aos buscadores para não indexar o site
 * (meta robots noindex + robots.txt com Disallow). Sem a variável, não faz nada.
 */
const homologNoIndex = (): Plugin => {
  const homolog = process.env.VITE_APP_ENV === 'homolog'
  return {
    name: 'avabot-homolog-noindex',
    apply: 'build',
    transformIndexHtml(html) {
      if (!homolog) return html
      return html.replace(
        /<meta name="robots" content="[^"]*"\s*\/?>/,
        '<meta name="robots" content="noindex, nofollow" />',
      )
    },
    generateBundle() {
      if (!homolog) return
      this.emitFile({ type: 'asset', fileName: 'robots.txt', source: 'User-agent: *\nDisallow: /\n' })
    },
  }
}

export default defineConfig({
  base: '/',
  plugins: [react(), tailwindcss(), homologNoIndex()],
})
