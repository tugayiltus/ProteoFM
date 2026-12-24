import react from '@vitejs/plugin-react';
import { defineConfig } from 'vitest/config';

const API = process.env.PROTEOFM_API ?? 'http://localhost:5080';

/** A chunk per group of libraries, so that a change in the app does not make the browser load them again. */
const vendorGroups = [
  { name: 'vendor-react', test: /node_modules\/(react|react-dom|scheduler)\//, priority: 40 },
  { name: 'vendor-router', test: /node_modules\/react-router\//, priority: 30 },
  { name: 'vendor-tanstack', test: /node_modules\/@tanstack\//, priority: 30 },
  { name: 'vendor-i18n', test: /node_modules\/(i18next|react-i18next)\//, priority: 30 },
];

export default defineConfig({
  plugins: [react()],
  resolve: { dedupe: ['react', 'react-dom'] },
  server: { port: 5173, strictPort: true, proxy: { '/api': API } },
  preview: { port: 4173, strictPort: true },
  build: {
    chunkSizeWarningLimit: 500,
    rolldownOptions: { output: { codeSplitting: { groups: vendorGroups } } },
  },
  test: {
    // Typing into a long form in jsdom is slow on a busy computer.
    testTimeout: 20_000,
    include: ['{src,test}/**/*.test.{ts,tsx}'],
    environment: 'node',
    setupFiles: ['./test/setup.ts'],
    restoreMocks: true,
    unstubGlobals: true,
  },
});
