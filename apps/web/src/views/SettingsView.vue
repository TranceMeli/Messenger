<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { RouterLink } from 'vue-router'
import { WAlert, WButton, WCard, WToggle } from '@weeoo/ui'
import { toFormError } from '@/lib/errors'
import { disablePush, enablePush, pushStatus, type PushStatus } from '@/lib/push'
import { api } from '@/services/api'
import { useChatStore } from '@/stores/chat'
import { useSettingsStore } from '@/stores/settings'
import { useThemeStore, type ThemeMode } from '@/stores/theme'

const settings = useSettingsStore()
const chat = useChatStore()
const theme = useThemeStore()

const loading = ref(!settings.loaded)
const loadError = ref<string | null>(null)
const saveError = ref<string | null>(null)

const mutedChats = computed(() => chat.conversations.filter((c) => c.isMuted))
const muteError = ref<string | null>(null)

// --- Mitteilungen auf diesem Gerät ------------------------------------------------------------------------------
const push = ref<PushStatus | null>(null)
const pushBusy = ref(false)
const pushError = ref<string | null>(null)
const pushNotice = ref<string | null>(null)

async function loadPush() {
  try {
    push.value = await pushStatus()
  } catch {
    // Ohne Antwort des Servers lässt sich nichts schalten. Die Zeile bleibt dann leer.
    push.value = null
  }
}

/** Der Schalter. Einschalten fragt den Browser um Erlaubnis, das geht nur aus diesem Klick heraus. */
async function togglePush(on: boolean) {
  pushError.value = null
  pushNotice.value = null
  pushBusy.value = true
  try {
    if (on) {
      const state = await enablePush()
      push.value = state === 'unavailable' ? { state, reason: 'browser' } : { state }
    } else {
      await disablePush()
      push.value = { state: 'off' }
    }
  } catch (e) {
    pushError.value = toFormError(e).message
    await loadPush()
  } finally {
    pushBusy.value = false
  }
}

async function sendTest() {
  pushError.value = null
  pushNotice.value = null
  pushBusy.value = true
  try {
    await api.push.test()
    pushNotice.value = 'Die Testmitteilung ist unterwegs.'
  } catch (e) {
    pushError.value = toFormError(e).message
    await loadPush()
  } finally {
    pushBusy.value = false
  }
}

const modes: { value: ThemeMode; label: string }[] = [
  { value: 'system', label: 'System' },
  { value: 'light', label: 'Hell' },
  { value: 'dark', label: 'Dunkel' },
]

onMounted(async () => {
  if (!chat.listLoaded) void chat.loadList()
  void loadPush()
  if (settings.loaded) return
  try {
    await settings.load()
  } catch (e) {
    loadError.value = toFormError(e).message
  } finally {
    loading.value = false
  }
})

/** Jeder Schalter speichert sofort, bei einem Fehler springt er zurück und sagt es. */
async function change(key: 'sendReadReceipts' | 'sendTyping', value: boolean) {
  saveError.value = null
  try {
    await settings.update({ [key]: value })
  } catch (e) {
    saveError.value = toFormError(e).message
  }
}

async function unmute(id: string) {
  muteError.value = null
  try {
    await chat.setMuted(id, false)
  } catch (e) {
    muteError.value = toFormError(e).message
  }
}
</script>

<template>
  <div class="mx-auto max-w-2xl" data-testid="settings-view">
    <h1 class="mb-1 text-3xl font-bold tracking-tight">Einstellungen</h1>
    <p class="mb-6 text-fg-2">Benachrichtigungen, Datenschutz und Darstellung.</p>

    <p v-if="loading" class="text-fg-2" role="status">Einstellungen werden geladen …</p>
    <WAlert v-else-if="loadError">{{ loadError }}</WAlert>

    <div v-else class="flex flex-col gap-6">
      <WAlert v-if="saveError" data-testid="settings-error">{{ saveError }}</WAlert>

      <WCard>
        <h2 class="mb-1 text-lg font-semibold">Benachrichtigungen</h2>
        <div class="divide-y divide-divider">
          <div data-testid="push-row">
            <!-- Vier Zustände wie im Mockup: eingeschaltet, ausgeschaltet, im Browser blockiert, hier nicht verfügbar. -->
            <WToggle
              v-if="push && (push.state === 'on' || push.state === 'off')"
              :model-value="push.state === 'on'"
              label="Push-Benachrichtigungen"
              :description="
                push.state === 'on'
                  ? 'Eingeschaltet. Du bekommst Mitteilungen zu neuen Nachrichten, wenn WeeOo nicht offen ist. Sie nennen den Chat, aber nie den Text. Stumme Chats melden sich nicht.'
                  : 'Ausgeschaltet. Du bekommst keine Mitteilungen auf diesem Gerät.'
              "
              :class="pushBusy ? 'pointer-events-none opacity-60' : ''"
              @update:model-value="togglePush($event)"
            />
            <div v-else-if="push" class="py-2">
              <p class="text-sm font-medium text-fg">Push-Benachrichtigungen</p>
              <p
                v-if="push.state === 'blocked'"
                class="text-xs text-fg-2"
                data-testid="push-blocked"
              >
                Im Browser blockiert. Erlaube Mitteilungen für WeeOo in den Website-Einstellungen
                deines Browsers und lade die Seite neu. Wir können das nicht für dich ändern.
              </p>
              <p
                v-else-if="push.reason === 'server'"
                class="text-xs text-fg-2"
                data-testid="push-unavailable"
              >
                Hier nicht verfügbar. Dieser Server ist für Mitteilungen nicht eingerichtet.
              </p>
              <p v-else class="text-xs text-fg-2" data-testid="push-unavailable">
                Hier nicht verfügbar. Dieser Browser unterstützt keine Push-Mitteilungen.
              </p>
            </div>
            <div v-else class="py-2">
              <p class="text-sm font-medium text-fg">Push-Benachrichtigungen</p>
              <p class="text-xs text-fg-2" role="status">Wird geprüft …</p>
            </div>
            <div v-if="push?.state === 'on'" class="pb-3">
              <WButton
                variant="secondary"
                :loading="pushBusy"
                data-testid="push-test"
                @click="sendTest"
                >Testmitteilung senden</WButton
              >
            </div>
            <WAlert v-if="pushError" class="mb-3" data-testid="push-error">{{ pushError }}</WAlert>
            <p
              v-if="pushNotice"
              class="pb-3 text-xs text-fg-2"
              role="status"
              data-testid="push-notice"
            >
              {{ pushNotice }}
            </p>
          </div>
          <div class="py-2" data-testid="muted-chats">
            <p class="text-sm font-medium text-fg">
              Stumme Chats <span class="text-fg-2">({{ mutedChats.length }})</span>
            </p>
            <p v-if="mutedChats.length === 0" class="text-xs text-fg-2">
              Du hast keinen Chat stummgeschaltet.
            </p>
            <WAlert v-if="muteError" class="mt-2">{{ muteError }}</WAlert>
            <ul v-if="mutedChats.length > 0" class="mt-1">
              <li
                v-for="c in mutedChats"
                :key="c.id"
                class="flex min-h-11 items-center justify-between gap-3"
              >
                <span class="truncate text-sm">{{ c.title }}</span>
                <WButton variant="secondary" :data-testid="`unmute-${c.id}`" @click="unmute(c.id)"
                  >Laut schalten</WButton
                >
              </li>
            </ul>
          </div>
        </div>
      </WCard>

      <WCard>
        <h2 class="mb-1 text-lg font-semibold">Datenschutz</h2>
        <div class="divide-y divide-divider">
          <div data-testid="setting-read-receipts">
            <WToggle
              :model-value="settings.settings.sendReadReceipts"
              label="Lesebestätigungen senden"
              description="Andere sehen, dass du gelesen hast. Ohne sie siehst du auch nicht, wer deine Nachrichten gelesen hat."
              @update:model-value="change('sendReadReceipts', $event)"
            />
            <p
              v-if="!settings.settings.sendReadReceipts"
              class="pb-3 text-xs text-fg-2"
              data-testid="read-receipts-note"
            >
              Du siehst bei deinen Nachrichten nur „Zugestellt“, nie „Gelesen“, und „Gelesen von n“
              in Gruppen entfällt. Deine Ungelesen-Zähler bleiben unverändert. Bereits gesendete
              Bestätigungen bleiben bestehen.
            </p>
          </div>
          <div data-testid="setting-typing">
            <WToggle
              :model-value="settings.settings.sendTyping"
              label="Tippanzeige senden"
              description="Andere sehen „schreibt …“. Ohne sie siehst du es auch bei anderen nicht."
              @update:model-value="change('sendTyping', $event)"
            />
          </div>
          <RouterLink
            to="/profile"
            class="flex min-h-11 items-center justify-between gap-3 py-2 hover:bg-surface-2"
          >
            <span class="text-sm font-medium text-fg">Zuletzt online</span>
            <span class="text-sm text-fg-2">Im Profil</span>
          </RouterLink>
          <RouterLink
            to="/devices"
            class="flex min-h-11 items-center justify-between gap-3 py-2 hover:bg-surface-2"
          >
            <span class="text-sm font-medium text-fg">Blockierte Personen</span>
            <span class="text-sm text-fg-2">Unter „Geräte“</span>
          </RouterLink>
        </div>
      </WCard>

      <WCard>
        <h2 class="mb-2 text-lg font-semibold">Darstellung</h2>
        <div class="flex flex-wrap gap-2" role="group" aria-label="Darstellung">
          <button
            v-for="m in modes"
            :key="m.value"
            type="button"
            class="inline-flex min-h-11 items-center rounded-full px-5 text-sm"
            :class="
              theme.mode === m.value
                ? 'bg-fg font-semibold text-surface'
                : 'bg-surface-2 font-medium text-fg hover:bg-surface-3'
            "
            :aria-pressed="theme.mode === m.value"
            :data-testid="`theme-${m.value}`"
            @click="theme.setMode(m.value)"
          >
            {{ m.label }}
          </button>
        </div>
      </WCard>

      <WCard>
        <h2 class="mb-1 text-lg font-semibold">Konto</h2>
        <div class="divide-y divide-divider">
          <RouterLink
            to="/devices"
            class="flex min-h-11 items-center py-2 text-sm font-medium hover:bg-surface-2"
            >Geräte und Sicherheit</RouterLink
          >
          <RouterLink
            to="/matching"
            class="flex min-h-11 items-center py-2 text-sm font-medium hover:bg-surface-2"
            >Matching</RouterLink
          >
          <RouterLink
            to="/profile"
            class="flex min-h-11 items-center py-2 text-sm font-medium hover:bg-surface-2"
            >Profil</RouterLink
          >
        </div>
      </WCard>
    </div>
  </div>
</template>
