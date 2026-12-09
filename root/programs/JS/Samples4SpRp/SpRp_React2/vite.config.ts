import react from '@vitejs/plugin-react'
import { defineConfig } from 'vite'

// SpRp_React2（#762）。**5177 で動かす**（IdP に登録した redirect_uri・post_logout_redirect_uri と同じ。別のポートに逃げない）
export default defineConfig({
  plugins: [react()],
  server: { port: 5177, strictPort: true },
  preview: { port: 5177, strictPort: true },
})
