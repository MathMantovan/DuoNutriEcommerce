import react from '@vitejs/plugin-react'
import { defineConfig } from 'vite'

// A loja chama /api/*; em dev o Vite encaminha para a API removendo o prefixo (em producao o Caddy faz o mesmo).
export default defineConfig({
  plugins: [react()],
  server: {
    port: 5174,
    proxy: { '/api': { target: process.env.API_URL ?? 'http://localhost:8080', changeOrigin: true, rewrite: (p) => p.replace(/^\/api/, '') } },
  },
})
