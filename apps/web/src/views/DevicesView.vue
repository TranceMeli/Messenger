<script setup lang="ts">
import { onMounted, ref } from 'vue'
import type { Device } from '@weeoo/models'
import { WAlert, WBadge, WButton, WCard } from '@weeoo/ui'
import BlockedPeople from '@/components/BlockedPeople.vue'
import { dateFormat } from '@weeoo/i18n'
import { t } from '@/i18n'
import { toFormError } from '@/lib/errors'
import { api } from '@/services/api'

const devices = ref<Device[]>([])
const loading = ref(true)
const error = ref<string | null>(null)
const busy = ref(false)

function lastSeen(device: Device): string {
  if (device.isCurrent) return t('devices.now')
  // Die API liefert UTC ohne Zeitzonen-Suffix.
  const iso = device.lastSeenAt.endsWith('Z') ? device.lastSeenAt : `${device.lastSeenAt}Z`
  return t('devices.lastActive', {
    date: dateFormat({ dateStyle: 'medium', timeStyle: 'short' }).format(new Date(iso)),
  })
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
    <h1 class="mb-1 text-3xl font-bold tracking-tight">{{ t('devices.title') }}</h1>
    <p class="mb-6 text-fg-2">
      {{ t('devices.intro') }}
    </p>

    <WAlert v-if="error" class="mb-4">{{ error }}</WAlert>
    <p v-if="loading" class="text-fg-2" role="status">{{ t('devices.loading') }}</p>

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
              <WBadge v-if="device.isCurrent" variant="success">{{ t('devices.current') }}</WBadge>
            </p>
            <p class="text-sm text-fg-2">{{ device.platform }} · {{ lastSeen(device) }}</p>
          </div>
          <WButton
            v-if="!device.isCurrent"
            variant="secondary"
            :disabled="busy"
            @click="revoke(device)"
          >
            {{ t('devices.logout') }}
          </WButton>
        </li>
      </ul>
    </WCard>

    <div v-if="devices.length > 1" class="mt-4">
      <WButton variant="danger" :loading="busy" @click="revokeOthers">{{
        t('devices.logoutOthers')
      }}</WButton>
    </div>

    <BlockedPeople />
  </div>
</template>
