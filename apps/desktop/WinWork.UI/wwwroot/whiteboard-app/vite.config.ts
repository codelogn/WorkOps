import { defineConfig } from 'vite'
import react from '@vitejs/plugin-react'

// Desktop WebView2 uses base '/'. Web embed build: WW_WEB_BASE=/whiteboard/ npm run build
export default defineConfig({
  base: process.env.WW_WEB_BASE || '/',
  plugins: [react()],
  optimizeDeps: {
    include: ['@excalidraw/excalidraw'],
  },
})
