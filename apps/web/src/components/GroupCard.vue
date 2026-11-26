<script setup lang="ts">
import { computed, ref } from 'vue'
import { RouterLink } from 'vue-router'
import type { GroupSummary } from '@weeoo/models'
import { WAvatar, WBadge, WButton, WCard, WDialog } from '@weeoo/ui'
import { describeReasons } from '@/lib/matchReasons'
import { topicStyle } from '@/lib/topics'

const props = defineProps<{ group: GroupSummary; busy?: boolean }>()
const emit = defineEmits<{ mute: [muted: boolean]; leave: [] }>()

const confirming = ref(false)

// Die Folgen für die eigene Rolle sollen vor der Entscheidung sichtbar sein, nicht danach überraschen.
const roleNote = computed(() => {
  if (props.group.memberCount <= 1)
    return 'Du bist das letzte Mitglied. Die Gruppe wird archiviert und nimmt niemanden mehr auf.'
  if (props.group.role === 'Admin')
    return 'Deine Admin-Rolle geht an einen Moderator, sonst an das dienstälteste Mitglied.'
  if (props.group.role === 'Moderator') return 'Du gibst deine Moderator-Rolle ab.'
  return null
})

function confirmLeave() {
  confirming.value = false
  emit('leave')
}

const topic = computed(() => topicStyle(props.group.topic))
const reasons = computed(() => describeReasons(props.group.reasons))
const roleLabel = computed(
  () => ({ Admin: 'Admin', Moderator: 'Moderator', Member: null })[props.group.role],
)
</script>

<template>
  <WCard :data-testid="`group-${group.id}`">
    <div class="flex items-center gap-3">
      <WAvatar
        :name="group.name"
        shape="rounded"
        :size="56"
        :background="topic.background"
        :foreground="topic.foreground"
      />
      <div class="min-w-0 flex-1">
        <h2 class="text-lg leading-tight font-semibold">{{ group.name }}</h2>
        <p class="text-sm text-fg-2">{{ group.memberCount }} Mitglieder · {{ topic.label }}</p>
      </div>
      <WBadge v-if="group.status === 'Inactive'" variant="neutral" data-testid="quiet-badge"
        >Ruhig</WBadge
      >
      <WBadge v-if="roleLabel" variant="primary">{{ roleLabel }}</WBadge>
    </div>

    <p
      v-if="group.seeksMembers"
      class="mt-3 flex items-center gap-2 text-sm"
      data-testid="seeks-members"
    >
      <WBadge variant="info">Sucht Mitglieder</WBadge>
      <span class="text-fg-2"
        >Die Gruppe ist klein geworden. Passende Menschen werden ihr zuerst zugeordnet.</span
      >
    </p>

    <!-- Status nie nur über Farbe: Das Symbol und der Text zeigen die Stummschaltung. -->
    <p
      v-if="group.isMuted"
      class="mt-3 flex items-center gap-1.5 text-sm text-fg-2"
      data-testid="muted-note"
    >
      <svg
        width="16"
        height="16"
        viewBox="0 0 24 24"
        fill="none"
        stroke="currentColor"
        stroke-width="2"
        stroke-linecap="round"
        stroke-linejoin="round"
        aria-hidden="true"
      >
        <path d="M18 8a6 6 0 0 0-9.3-5M6 6c0 7-3 9-3 9h12M10.3 21a2 2 0 0 0 3.4 0M2 2l20 20" />
      </svg>
      Stummgeschaltet
    </p>

    <section v-if="reasons.length > 0" class="mt-4" aria-label="Warum diese Gruppe?">
      <h3 class="mb-1.5 text-sm font-semibold text-fg-2">Warum du hier bist</h3>
      <ul class="flex flex-col gap-1">
        <li v-for="(text, index) in reasons" :key="index" class="flex gap-2 text-[15px]">
          <svg
            width="18"
            height="18"
            viewBox="0 0 24 24"
            fill="none"
            stroke="currentColor"
            stroke-width="2.4"
            stroke-linecap="round"
            stroke-linejoin="round"
            aria-hidden="true"
            class="mt-0.5 shrink-0 text-success-fg"
          >
            <path d="M5 12.5l4.5 4.5L19 7.5" />
          </svg>
          <span>{{ text }}</span>
        </li>
      </ul>
    </section>

    <div class="mt-4 flex flex-wrap gap-2 border-t border-line pt-4">
      <WButton
        variant="secondary"
        :disabled="busy"
        :aria-pressed="group.isMuted"
        data-testid="mute-button"
        @click="emit('mute', !group.isMuted)"
      >
        {{ group.isMuted ? 'Stummschaltung aufheben' : 'Stummschalten' }}
      </WButton>
      <RouterLink
        :to="`/groups/${group.id}`"
        class="inline-flex min-h-11 items-center rounded-md border border-line px-4 text-sm font-semibold hover:bg-surface-2"
        data-testid="details-link"
      >
        Mitglieder &amp; Details
      </RouterLink>
      <WButton
        variant="ghost"
        :disabled="busy"
        data-testid="leave-button"
        @click="confirming = true"
      >
        Gruppe verlassen
      </WButton>
    </div>

    <WDialog :open="confirming" :title="`„${group.name}“ verlassen?`" @close="confirming = false">
      <ul class="list-disc space-y-1.5 pl-5">
        <li>Du bekommst keine Nachrichten dieser Gruppe mehr.</li>
        <li>Die Gruppe wird dir nicht wieder automatisch zugeordnet.</li>
        <li>Das hilft uns, künftig besser zu dir passende Gruppen zu finden.</li>
        <li v-if="roleNote" class="font-semibold text-fg">{{ roleNote }}</li>
      </ul>
      <template #actions>
        <WButton
          variant="secondary"
          data-autofocus
          data-testid="leave-cancel"
          @click="confirming = false"
        >
          Abbrechen
        </WButton>
        <WButton variant="danger" data-testid="leave-confirm" @click="confirmLeave">
          Gruppe verlassen
        </WButton>
      </template>
    </WDialog>
  </WCard>
</template>
