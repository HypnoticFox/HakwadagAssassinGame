import { fileURLToPath, URL } from 'node:url'

import vue from '@vitejs/plugin-vue'
import { defineConfig } from 'vite'
import { VitePWA } from 'vite-plugin-pwa'

export default defineConfig({
  plugins: [
    vue(),
    VitePWA({
      // vite-plugin-pwa calls its automatic registration mode "autoUpdate".
      registerType: 'autoUpdate',
      // Registration is handled manually in main.ts (with broken-registration
      // healing); the plugin must not inject its own register script.
      injectRegister: null,
      strategies: 'injectManifest',
      srcDir: 'src',
      filename: 'sw.ts',
      injectManifest: {
        globPatterns: ['**/*.{js,css,html,ico,png,svg}'],
      },
      manifest: {
        id: '/',
        name: 'Hakwadag Tagspel',
        short_name: 'Hakwadag',
        description: 'Een tagspel in het echt voor je groep.',
        theme_color: '#172554',
        background_color: '#f8fafc',
        display: 'standalone',
        start_url: '/',
        related_applications: [
          {
            platform: 'webapp',
            url: '/manifest.webmanifest',
            // Not URL-resolved by the manifest parser: must be the absolute app id.
            id: 'https://hakwadag-app.jarnovos.com/',
          },
        ],
        icons: [
          {
            src: '/icons/icon-192.png',
            sizes: '192x192',
            type: 'image/png',
            purpose: 'any',
          },
          {
            src: '/icons/icon-512.png',
            sizes: '512x512',
            type: 'image/png',
            purpose: 'any',
          },
          {
            src: '/icons/icon-maskable-512.png',
            sizes: '512x512',
            type: 'image/png',
            purpose: 'maskable',
          },
        ],
      },
      devOptions: {
        enabled: true,
        // The custom worker uses ESM imports, so it must be registered as a module in dev.
        type: 'module',
      },
    }),
  ],
  resolve: {
    alias: {
      '@': fileURLToPath(new URL('./src', import.meta.url)),
    },
  },
  server: {
    allowedHosts: process.env.VITE_ALLOWED_HOST ? [process.env.VITE_ALLOWED_HOST] : true,
  },
})
