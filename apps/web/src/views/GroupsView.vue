<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { RouterLink } from 'vue-router'
import { WAlert } from '@weeoo/ui'
import GroupCard from '@/components/GroupCard.vue'
import WaitingCard from '@/components/WaitingCard.vue'
import { toFormError } from '@/lib/errors'
import { usePolling } from '@/lib/polling'
import { useMatchingStore } from '@/stores/matching'

const matching = useMatchingStore()

const loading = ref(true)
const error = ref<string | null>(null)
const waiting = computed(() => matching.status?.state === 'Waiting')

async function refresh(): Promise<boolean> {
  await Promise.all([matching.loadStatus(), matching.loadGroups()])
  return matching.status?.state === 'Waiting'
}

const polling = usePolling(refresh)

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
      <div v-if="matching.groups.length > 0" class="flex flex-col gap-4">
        <GroupCard v-for="group in matching.groups" :key="group.id" :group="group" />
      </div>

      <WaitingCard v-else-if="waiting" :status="matching.status" />

      <p v-else class="text-fg-2" data-testid="no-groups">
        Du hast noch keine Gruppe.
        <RouterLink to="/onboarding/interests" class="font-semibold text-fg underline"
          >Interessen auswählen</RouterLink
        >
      </p>
    </template>
  </div>
</template>
