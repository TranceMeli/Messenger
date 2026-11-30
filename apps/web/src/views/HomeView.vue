<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { RouterLink } from 'vue-router'
import { WAlert, WBadge, WCard } from '@weeoo/ui'
import WaitingCard from '@/components/WaitingCard.vue'
import { t } from '@/i18n'
import { toFormError } from '@/lib/errors'
import { usePolling } from '@/lib/polling'
import { useAuthStore } from '@/stores/auth'
import { useMatchingStore } from '@/stores/matching'

const auth = useAuthStore()
const matching = useMatchingStore()

const error = ref<string | null>(null)
const state = computed(() => matching.status?.state)
const groups = computed(() => matching.groups)

const subtitle = computed(() => {
  if (state.value === 'InGroup') {
    const count = matching.status?.groupCount ?? groups.value.length
    return count === 1 ? t('home.inOneGroup') : t('home.inGroups', { count })
  }
  return t('home.searching')
})

/** Lädt den Status. Bei einer neuen Zuordnung kommen die Gruppen dazu. Gibt `false` zurück, sobald das Warten vorbei ist. */
async function refresh(): Promise<boolean> {
  await matching.loadStatus()
  if (matching.status?.state === 'InGroup') {
    await matching.loadGroups()
    return false
  }
  return true
}

// Solange der Nutzer wartet, fragen wir regelmäßig nach. Eine Zuordnung erscheint so ohne Neuladen.
const polling = usePolling(refresh)

onMounted(async () => {
  try {
    if (await refresh()) polling.start()
  } catch (e) {
    error.value = toFormError(e).message
  }
})
</script>

<template>
  <section class="rounded-xl bg-primary p-8 text-on-primary">
    <h1 class="text-3xl font-bold tracking-tight">
      {{ t('home.hello', { name: auth.user?.displayName ?? '' }) }}
    </h1>
    <p class="mt-2 max-w-xl text-base">{{ subtitle }}</p>
  </section>

  <WAlert v-if="error" class="mt-6">{{ error }}</WAlert>

  <div class="mt-6 grid gap-4 sm:grid-cols-2">
    <WaitingCard v-if="state === 'Waiting'" :status="matching.status" />

    <WCard v-else-if="state === 'InGroup'" data-testid="group-summary">
      <div class="mb-2 flex items-center gap-2">
        <h2 class="text-lg font-semibold">{{ t('home.yourGroups') }}</h2>
        <WBadge variant="success">{{ t('home.matched') }}</WBadge>
      </div>
      <ul class="mb-3 flex flex-col gap-1">
        <li v-for="group in groups" :key="group.id" class="font-medium">{{ group.name }}</li>
      </ul>
      <RouterLink to="/groups" class="inline-flex min-h-11 items-center font-semibold underline">{{
        t('home.toGroups')
      }}</RouterLink>
    </WCard>

    <WCard>
      <div class="mb-2 flex items-center gap-2">
        <h2 class="text-lg font-semibold">{{ t('home.profile') }}</h2>
        <WBadge variant="success">{{ t('home.ready') }}</WBadge>
      </div>
      <p class="mb-3 text-sm text-fg-2">
        {{ t('home.profileHint') }}
      </p>
      <RouterLink to="/profile" class="inline-flex min-h-11 items-center font-semibold underline">{{
        t('home.editProfile')
      }}</RouterLink>
    </WCard>
  </div>
</template>
