import { fileURLToPath } from 'node:url'
import tailwindcss from '@tailwindcss/vite'
import react from '@vitejs/plugin-react'
import { defineConfig } from 'vite'

// O front chama /api/*; em dev o Vite encaminha para a API (sem CORS) removendo o prefixo.
export default defineConfig({
  plugins: [react(), tailwindcss()],
  resolve: {
    // '@/' aponta para src/: mantem visivel de qual modulo cada import vem.
    alias: { '@': fileURLToPath(new URL('./src', import.meta.url)) },
  },
  server: {
    port: 5173,
    proxy: {
      '/api': {
        target: process.env.API_URL ?? 'http://localhost:8080',
        changeOrigin: true,
        rewrite: (path) => path.replace(/^\/api/, ''),
      },
    },
  },
})
