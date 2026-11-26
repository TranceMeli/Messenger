<script setup lang="ts">
import { onMounted, ref } from 'vue'
import type { Device } from '@weeoo/models'
import { WAlert, WBadge, WButton, WCard } from '@weeoo/ui'
import BlockedPeople from '@/components/BlockedPeople.vue'
import { toFormError } from '@/lib/errors'
import { api } from '@/services/api'

const devices = ref<Device[]>([])
const loading = ref(true)
const error = ref<string | null>(null)
const busy = ref(false)

const dateFormat = new Intl.DateTimeFormat('de-DE', { dateStyle: 'medium', timeStyle: 'short' })

function lastSeen(device: Device): string {
  if (device.isCurrent) return 'Jetzt aktiv'
  // Die API liefert UTC ohne Zeitzonen-Suffix.
  const iso = device.lastSeenAt.endsWith('Z') ? device.lastSeenAt : `${device.lastSeenAt}Z`
  return `Zuletzt aktiv: ${dateFormat.format(new Date(iso))}`
}

async function load() {
  try {
    devices.value = await api.devices.list()
  } catch (e) {
    error.value = toFormError(e).message
  } finally {
    loading.value = false
  }
}

async function revoke(device: Device) {
  busy.value = true
  error.value = null
  try {
    await api.devices.revoke(device.id)
    await load()
  } catch (e) {
    error.value = toFormError(e).message
  } finally {
    busy.value = false
  }
}

async function revokeOthers() {
  busy.value = true
  error.value = null
  try {
    await api.devices.revokeOthers()
    await load()
  } catch (e) {
    error.value = toFormError(e).message
  } finally {
    busy.value = false
  }
}

onMounted(load)
</script>

<template>
  <div class="mx-auto max-w-2xl">
    <h1 class="mb-1 text-3xl font-bold tracking-tight">Geräte</h1>
    <p class="mb-6 text-fg-2">
      Hier siehst du, wo du angemeldet bist. Melde Geräte ab, die du nicht kennst. Darunter findest du deine blockierten Personen.
    </p>

    <WAlert v-if="error" class="mb-4">{{ error }}</WAlert>
    <p v-if="loading" class="text-fg-2" role="status">Geräte werden geladen …</p>

    <WCard v-else>
      <ul class="divide-y divide-divider">
        <li
          v-for="device in devices"
          :key="device.id"
          class="flex flex-wrap items-center gap-3 py-3 first:pt-0 last:pb-0"
        >
          <div class="min-w-0 flex-1">
            <p class="flex items-center gap-2 font-semibold">
              {{ device.name }}
              <WBadge v-if="device.isCurrent" variant="success">Dieses Gerät</WBadge>
            </p>
            <p class="text-sm text-fg-2">{{ device.platform }} · {{ lastSeen(device) }}</p>
          </div>
          <WButton
            v-if="!device.isCurrent"
            variant="secondary"
            :disabled="busy"
            @click="revoke(device)"
          >
            Abmelden
          </WButton>
        </li>
      </ul>
    </WCard>

    <div v-if="devices.length > 1" class="mt-4">
      <WButton variant="danger" :loading="busy" @click="revokeOthers"
        >Alle anderen Geräte abmelden</WButton
      >
    </div>

    <BlockedPeople />
  </div>
</template>
