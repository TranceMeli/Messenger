<script setup lang="ts">
import { onMounted, ref } from 'vue'
import type { BlockedUser } from '@weeoo/models'
import { WAlert, WButton, WCard } from '@weeoo/ui'
import { t } from '@/i18n'
import { toFormError } from '@/lib/errors'
import { api } from '@/services/api'

const people = ref<BlockedUser[]>([])
const loading = ref(true)
const error = ref<string | null>(null)
const busyId = ref<string | null>(null)

async function load() {
  try {
    people.value = await api.blocks.list()
  } catch (e) {
    error.value = toFormError(e).message
  } finally {
    loading.value = false
  }
}

async function unblock(person: BlockedUser) {
  busyId.value = person.userId
  error.value = null
  try {
    await api.blocks.unblock(person.userId)
    await load()
  } catch (e) {
    error.value = toFormError(e).message
  } finally {
    busyId.value = null
  }
}

onMounted(load)
</script>

<template>
  <section aria-labelledby="blocked-heading" class="mt-10" data-testid="blocked-people">
    <h2 id="blocked-heading" class="mb-1 text-xl font-bold tracking-tight">
      {{ t('blocked.title') }}
    </h2>
    <p class="mb-4 text-fg-2">
      {{ t('blocked.intro') }}
    </p>

    <WAlert v-if="error" class="mb-4">{{ error }}</WAlert>
    <p v-if="loading" class="text-fg-2" role="status">{{ t('common.loading') }}</p>

    <WCard v-else>
      <p v-if="people.length === 0" class="text-fg-2" data-testid="no-blocked">
        {{ t('blocked.none') }}
      </p>
      <ul v-else class="divide-y divide-divider">
        <li
          v-for="person in people"
          :key="person.userId"
          class="flex flex-wrap items-center gap-3 py-3 first:pt-0 last:pb-0"
          :data-testid="`blocked-${person.userId}`"
        >
          <span class="min-w-0 flex-1 font-semibold">{{ person.displayName }}</span>
          <WButton
            variant="secondary"
            :loading="busyId === person.userId"
            :aria-label="t('blocked.unblockFor', { name: person.displayName })"
            @click="unblock(person)"
          >
            {{ t('blocked.unblock') }}
          </WButton>
        </li>
      </ul>
    </WCard>
  </section>
</template>
