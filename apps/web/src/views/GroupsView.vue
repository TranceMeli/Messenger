<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { RouterLink } from 'vue-router'
import type { GroupSummary } from '@weeoo/models'
import { WAlert, WToast } from '@weeoo/ui'
import GroupCard from '@/components/GroupCard.vue'
import WaitingCard from '@/components/WaitingCard.vue'
import { toFormError } from '@/lib/errors'
import { usePolling } from '@/lib/polling'
import { useMatchingStore } from '@/stores/matching'

const matching = useMatchingStore()

const loading = ref(true)
const error = ref<string | null>(null)
const actionError = ref<string | null>(null)
const waiting = computed(() => matching.status?.state === 'Waiting')

async function refresh(): Promise<boolean> {
  await Promise.all([matching.loadStatus(), matching.loadGroups()])
  return matching.status?.state === 'Waiting'
}

const polling = usePolling(refresh)

interface Toast {
  id: number
  message: string
  undo?: () => Promise<void>
}
const toast = ref<Toast | null>(null)
const busy = ref(false)
let toastCounter = 0

function showToast(message: string, undo?: () => Promise<void>) {
  toast.value = { id: ++toastCounter, message, undo }
}

async function setMuted(group: GroupSummary, muted: boolean) {
  actionError.value = null
  try {
    await matching.setMuted(group.id, muted)
    showToast(
      muted
        ? `„${group.name}“ ist stummgeschaltet.`
        : `Stummschaltung für „${group.name}“ aufgehoben.`,
      muted ? () => setMuted(group, false) : undefined,
    )
  } catch (e) {
    actionError.value = toFormError(e).message
  }
}

async function leave(group: GroupSummary) {
  actionError.value = null
  busy.value = true
  try {
    await matching.leaveGroup(group.id)
    showToast(`Du hast „${group.name}“ verlassen.`)
    // Ohne weitere Gruppe wartet man wieder, dann soll die Anzeige von selbst nachziehen.
    if (waiting.value) polling.start()
  } catch (e) {
    actionError.value = toFormError(e).message
  } finally {
    busy.value = false
  }
}

async function undoToast() {
  const undo = toast.value?.undo
  toast.value = null
  await undo?.()
}

onMounted(async () => {
  try {
    if (await refresh()) polling.start()
  } catch (e) {
    error.value = toFormError(e).message
  } finally {
    loading.value = false
  }
})
</script>

<template>
  <div class="mx-auto max-w-2xl">
    <h1 class="mb-1 text-3xl font-bold tracking-tight">Meine Gruppen</h1>
    <p class="mb-6 text-fg-2">
      Automatisch für dich gefunden. Du kannst jederzeit deine Einstellungen ändern.
    </p>

    <p v-if="loading" class="text-fg-2" role="status">Gruppen werden geladen …</p>
    <WAlert v-else-if="error">{{ error }}</WAlert>

    <template v-else>
      <WAlert v-if="actionError" class="mb-4">{{ actionError }}</WAlert>

      <div v-if="matching.groups.length > 0" class="flex flex-col gap-4">
        <GroupCard
          v-for="group in matching.groups"
          :key="group.id"
          :group="group"
          :busy="busy"
          @mute="setMuted(group, $event)"
          @leave="leave(group)"
        />
      </div>

      <WaitingCard v-else-if="waiting" :status="matching.status" />

      <p v-else class="text-fg-2" data-testid="no-groups">
        Du hast noch keine Gruppe.
        <RouterLink to="/matching" class="font-semibold text-fg underline"
          >Interessen auswählen</RouterLink
        >
      </p>
    </template>

    <div class="pointer-events-none fixed inset-x-0 bottom-4 z-40 flex justify-center px-4">
      <WToast
        v-if="toast"
        :key="toast.id"
        class="pointer-events-auto w-full max-w-md"
        :message="toast.message"
        :action-label="toast.undo ? 'Rückgängig' : undefined"
        :duration="toast.undo ? 8000 : 5000"
        @action="undoToast"
        @dismiss="toast = null"
      />
    </div>
  </div>
</template>
