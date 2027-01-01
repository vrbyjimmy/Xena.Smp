import { fileURLToPath } from 'node:url'
import vue from '@vitejs/plugin-vue'
import { defineConfig } from 'vitest/config'

export default defineConfig({
  plugins: [vue()],

  // relative: a reverse proxy may serve the site below a path
  base: './',
  build: {
    outDir: fileURLToPath(new URL('../Xena.Smp.Server/wwwroot/admin', import.meta.url)),
    emptyOutDir: true,
    // the content security policy of the server allows no inlined files but pictures
    assetsInlineLimit: 0,
  },
  server: {
    // `npm run dev` with the server running beside it
    proxy: { '/api': { target: process.env.XENA_SMP_SERVER ?? 'https://localhost:5001', secure: false } },
  },
  test: {
    environment: 'jsdom',
    include: ['src/**/*.test.ts'],
  },
})
