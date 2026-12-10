import react from '@vitejs/plugin-react'
import { defineConfig } from 'vite'

// SpRp_React（#649）。**5173 で動かす**（IdP に登録した redirect_uri と同じ。別のポートに逃げない）。
//   vite preview（E2E の Spa2E2E.ps1 がビルドした dist を配る。#752）も、同じポートにする
export default defineConfig({
  plugins: [react()],
  server: { port: 5173, strictPort: true },
  preview: { port: 5173, strictPort: true },
})
