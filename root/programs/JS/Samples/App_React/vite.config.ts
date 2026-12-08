import { fileURLToPath } from 'node:url'
import react from '@vitejs/plugin-react'
import { defineConfig } from 'vite'

// 汎用 DTO の TypeScript 版（JS/Libraries/TS）は、ビルドした dist ではなくソースを直に使う（#573）。
// dist を作り忘れても古いものを使わず、ライブラリを直せば、そのまま画面に効く（README.md 1 節）。
const dtoSrc = fileURLToPath(new URL('../../Libraries/TS/src', import.meta.url))

// https://vite.dev/config/
export default defineConfig({
  plugins: [react()],
  resolve: {
    alias: {
      'opentouryo-frontend-dto': dtoSrc + '/index.ts',
    },
  },
  server: {
    // 5175（App_Blazor の 5174・SpRp_React の 5173 と同時に動かせる）。StartUp.ps1 も同じ値
    port: 5175,
    strictPort: true,
    fs: {
      // プロジェクトの外（JS/Libraries/TS）のソースを読むため
      allow: ['.', dtoSrc],
    },
  },
})
