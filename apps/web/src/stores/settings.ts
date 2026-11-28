import { defineStore } from 'pinia'
import { ref } from 'vue'
import type { UserSettings } from '@weeoo/models'
import { api } from '@/services/api'
import { useChatStore } from '@/stores/chat'

/**
 * Die Datenschutz-Einstellungen des Nutzers. Der Server setzt sie immer selbst durch (Lesebestätigungen, Tippanzeige),
 * die Oberfläche spart sich nur unnötige Anfragen. Bis sie geladen sind, gilt die Vorgabe „an“.
 */
export const useSettingsStore = defineStore('settings', () => {
  const settings = ref<UserSettings>({ sendReadReceipts: true, sendTyping: true })
  const loaded = ref(false)

  async function load() {
    settings.value = await api.settings.get()
    loaded.value = true
  }

  /**
   * Speichert und übernimmt sofort, bei einem Fehler zurück. Ändern sich die Lesebestätigungen, sehen eigene Nachrichten
   * anders aus (Haken, „Gelesen von n“): Die geöffneten Verläufe laden ihren Stand neu.
   */
  async function update(change: Partial<UserSettings>) {
    const before = settings.value
    const next = { ...before, ...change }
    settings.value = next
    try {
      settings.value = await api.settings.update(next)
    } catch (e) {
      settings.value = before
      throw e
    }
    if (before.sendReadReceipts !== settings.value.sendReadReceipts)
      void useChatStore().refreshAllStatuses()
  }

  function reset() {
    settings.value = { sendReadReceipts: true, sendTyping: true }
    loaded.value = false
  }

  return { settings, loaded, load, update, reset }
})
