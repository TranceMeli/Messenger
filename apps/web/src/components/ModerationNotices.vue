<script setup lang="ts">
import { onMounted, ref } from 'vue'
import type { ModerationNotice } from '@weeoo/models'
import { WButton } from '@weeoo/ui'
import { api } from '@/services/api'

const notices = ref<ModerationNotice[]>([])

// Hinweise sind wichtig, aber kein Grund, die Seite zu blockieren: Scheitert das Laden, bleibt der Rest nutzbar.
async function load() {
  try {
    notices.value = await api.moderation.notices()
  } catch {
    notices.value = []
  }
}

async function acknowledge(notice: ModerationNotice) {
  try {
    await api.moderation.acknowledge(notice.id)
    notices.value = notices.value.filter((n) => n.id !== notice.id)
  } catch {
    // Der Hinweis bleibt sichtbar und lässt sich erneut bestätigen.
  }
}

// Bewusst nur die Entscheidung: kein Hinweis darauf, wer gemeldet hat oder was gemeldet wurde.
function text(notice: ModerationNotice): string {
  return notice.type === 'Removal'
    ? `Du wurdest aus der Gruppe „${notice.groupName}“ entfernt. Sie wird dir nicht wieder zugeordnet.`
    : `Du wurdest in der Gruppe „${notice.groupName}“ verwarnt. Bitte halte dich an die Gruppenregeln.`
}

onMounted(load)
defineExpose({ load })
</script>

<template>
  <ul
    v-if="notices.length > 0"
    class="mb-6 flex flex-col gap-3"
    data-testid="moderation-notices"
    aria-label="Hinweise der Moderation"
  >
    <li
      v-for="notice in notices"
      :key="notice.id"
      role="status"
      class="flex flex-wrap items-center gap-3 rounded-md bg-warning-bg px-4 py-3 text-sm text-warning-fg"
      :data-testid="`notice-${notice.type}`"
    >
      <span class="min-w-0 flex-1">
        <strong>{{ notice.type === 'Removal' ? 'Entfernt' : 'Verwarnung' }}:</strong>
        {{ text(notice) }}
      </span>
      <WButton variant="secondary" @click="acknowledge(notice)">Verstanden</WButton>
    </li>
  </ul>
</template>
