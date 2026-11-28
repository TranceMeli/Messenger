import '@fontsource-variable/inter'
import { createPinia } from 'pinia'
import { createApp } from 'vue'
import App from './App.vue'
import { router } from './router'
import './style.css'
import { listenForNotificationClicks } from './lib/push'
import { useThemeStore } from './stores/theme'

const app = createApp(App)
const pinia = createPinia()
app.use(pinia)

// Theme vor dem ersten Rendern setzen, damit es kein Aufblitzen im falschen Modus gibt.
useThemeStore().init()

app.use(router)
listenForNotificationClicks(router)
app.mount('#app')
