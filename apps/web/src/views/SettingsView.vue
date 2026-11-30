<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { RouterLink } from 'vue-router'
import { LOCALES, locale } from '@weeoo/i18n'
import { WAlert, WButton, WCard, WToggle } from '@weeoo/ui'
import { t } from '@/i18n'
import { chooseLanguage } from '@/lib/language'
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
    pushNotice.value = t('settings.testSent')
  } catch (e) {
    pushError.value = toFormError(e).message
    await loadPush()
  } finally {
    pushBusy.value = false
  }
}

const modes = computed<{ value: ThemeMode; label: string }[]>(() => [
  { value: 'system', label: t('settings.theme.system') },
  { value: 'light', label: t('settings.theme.light') },
  { value: 'dark', label: t('settings.theme.dark') },
])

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
    <h1 class="mb-1 text-3xl font-bold tracking-tight">{{ t('settings.title') }}</h1>
    <p class="mb-6 text-fg-2">{{ t('settings.intro') }}</p>

    <p v-if="loading" class="text-fg-2" role="status">{{ t('settings.loading') }}</p>
    <WAlert v-else-if="loadError">{{ loadError }}</WAlert>

    <div v-else class="flex flex-col gap-6">
      <WAlert v-if="saveError" data-testid="settings-error">{{ saveError }}</WAlert>

      <WCard>
        <h2 class="mb-1 text-lg font-semibold">{{ t('settings.notifications') }}</h2>
        <div class="divide-y divide-divider">
          <div data-testid="push-row">
            <!-- Vier Zustände wie im Mockup: eingeschaltet, ausgeschaltet, im Browser blockiert, hier nicht verfügbar. -->
            <WToggle
              v-if="push && (push.state === 'on' || push.state === 'off')"
              :model-value="push.state === 'on'"
              :label="t('settings.push')"
              :description="push.state === 'on' ? t('settings.pushOn') : t('settings.pushOff')"
              :class="pushBusy ? 'pointer-events-none opacity-60' : ''"
              @update:model-value="togglePush($event)"
            />
            <div v-else-if="push" class="py-2">
              <p class="text-sm font-medium text-fg">{{ t('settings.push') }}</p>
              <p
                v-if="push.state === 'blocked'"
                class="text-xs text-fg-2"
                data-testid="push-blocked"
              >
                {{ t('settings.pushBlocked') }}
              </p>
              <p
                v-else-if="push.reason === 'server'"
                class="text-xs text-fg-2"
                data-testid="push-unavailable"
              >
                {{ t('settings.pushServer') }}
              </p>
              <p v-else class="text-xs text-fg-2" data-testid="push-unavailable">
                {{ t('settings.pushBrowser') }}
              </p>
            </div>
            <div v-else class="py-2">
              <p class="text-sm font-medium text-fg">{{ t('settings.push') }}</p>
              <p class="text-xs text-fg-2" role="status">{{ t('settings.pushChecking') }}</p>
            </div>
            <div v-if="push?.state === 'on'" class="pb-3">
              <WButton
                variant="secondary"
                :loading="pushBusy"
                data-testid="push-test"
                @click="sendTest"
                >{{ t('settings.pushTest') }}</WButton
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
              {{ t('settings.mutedChats') }}
              <span class="text-fg-2">({{ mutedChats.length }})</span>
            </p>
            <p v-if="mutedChats.length === 0" class="text-xs text-fg-2">
              {{ t('settings.noMuted') }}
            </p>
            <WAlert v-if="muteError" class="mt-2">{{ muteError }}</WAlert>
            <ul v-if="mutedChats.length > 0" class="mt-1">
              <li
                v-for="c in mutedChats"
                :key="c.id"
                class="flex min-h-11 items-center justify-between gap-3"
              >
                <span class="truncate text-sm">{{ c.title }}</span>
                <WButton
                  variant="secondary"
                  :data-testid="`unmute-${c.id}`"
                  @click="unmute(c.id)"
                  >{{ t('settings.unmute') }}</WButton
                >
              </li>
            </ul>
          </div>
        </div>
      </WCard>

      <WCard>
        <h2 class="mb-1 text-lg font-semibold">{{ t('settings.privacy') }}</h2>
        <div class="divide-y divide-divider">
          <div data-testid="setting-read-receipts">
            <WToggle
              :model-value="settings.settings.sendReadReceipts"
              :label="t('settings.receipts')"
              :description="t('settings.receiptsDesc')"
              @update:model-value="change('sendReadReceipts', $event)"
            />
            <p
              v-if="!settings.settings.sendReadReceipts"
              class="pb-3 text-xs text-fg-2"
              data-testid="read-receipts-note"
            >
              {{ t('settings.receiptsOff') }}
            </p>
          </div>
          <div data-testid="setting-typing">
            <WToggle
              :model-value="settings.settings.sendTyping"
              :label="t('settings.typing')"
              :description="t('settings.typingDesc')"
              @update:model-value="change('sendTyping', $event)"
            />
          </div>
          <RouterLink
            to="/profile"
            class="flex min-h-11 items-center justify-between gap-3 py-2 hover:bg-surface-2"
          >
            <span class="text-sm font-medium text-fg">{{ t('settings.lastSeen') }}</span>
            <span class="text-sm text-fg-2">{{ t('settings.inProfile') }}</span>
          </RouterLink>
          <RouterLink
            to="/devices"
            class="flex min-h-11 items-center justify-between gap-3 py-2 hover:bg-surface-2"
          >
            <span class="text-sm font-medium text-fg">{{ t('settings.blocked') }}</span>
            <span class="text-sm text-fg-2">{{ t('settings.underDevices') }}</span>
          </RouterLink>
        </div>
      </WCard>

      <WCard>
        <h2 class="mb-2 text-lg font-semibold">{{ t('settings.appearance') }}</h2>
        <div class="flex flex-wrap gap-2" role="group" :aria-label="t('settings.appearance')">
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
        <h2 class="mb-2 text-lg font-semibold">{{ t('settings.language') }}</h2>
        <div class="flex flex-wrap gap-2" role="group" :aria-label="t('settings.language')">
          <button
            v-for="l in LOCALES"
            :key="l.value"
            type="button"
            class="inline-flex min-h-11 items-center rounded-full px-5 text-sm"
            :class="
              locale === l.value
                ? 'bg-fg font-semibold text-surface'
                : 'bg-surface-2 font-medium text-fg hover:bg-surface-3'
            "
            :aria-pressed="locale === l.value"
            :lang="l.value"
            :data-testid="`language-${l.value}`"
            @click="chooseLanguage(l.value)"
          >
            {{ l.label }}
          </button>
        </div>
      </WCard>

      <WCard>
        <h2 class="mb-1 text-lg font-semibold">{{ t('settings.account') }}</h2>
        <div class="divide-y divide-divider">
          <RouterLink
            to="/devices"
            class="flex min-h-11 items-center py-2 text-sm font-medium hover:bg-surface-2"
            >{{ t('settings.devicesLink') }}</RouterLink
          >
          <RouterLink
            to="/matching"
            class="flex min-h-11 items-center py-2 text-sm font-medium hover:bg-surface-2"
            >{{ t('settings.matchingLink') }}</RouterLink
          >
          <RouterLink
            to="/profile"
            class="flex min-h-11 items-center py-2 text-sm font-medium hover:bg-surface-2"
            >{{ t('settings.profileLink') }}</RouterLink
          >
        </div>
      </WCard>
    </div>
  </div>
</template>
