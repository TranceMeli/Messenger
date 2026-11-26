<script setup lang="ts">
import { computed } from 'vue'
import { RouterLink } from 'vue-router'
import type { MatchingStatus } from '@weeoo/models'
import { WBadge, WCard } from '@weeoo/ui'
import { formatAgo } from '@/lib/time'

const props = defineProps<{ status: MatchingStatus | null; now?: Date }>()

const checked = computed(() =>
  props.status?.lastCheckedAt
    ? `Zuletzt geprüft ${formatAgo(props.status.lastCheckedAt, props.now)}`
    : 'Noch nicht geprüft',
)
</script>

<template>
  <WCard data-testid="matching-status">
    <div class="mb-2 flex items-center gap-2">
      <h2 class="text-lg font-semibold">Deine Gruppe</h2>
      <WBadge variant="warning">Wird gesucht</WBadge>
    </div>
    <p class="mb-3 text-fg-2">
      Eine Gruppe entsteht, sobald genug Menschen gut zusammenpassen. Das kann etwas dauern. Du
      wirst automatisch zugeordnet.
    </p>

    <ol class="mb-3 flex flex-col gap-2 text-[15px]" aria-label="Ablauf">
      <li class="flex items-start gap-2.5">
        <span
          class="mt-0.5 flex size-6 shrink-0 items-center justify-center rounded-full bg-fg text-fg-inverse"
          aria-hidden="true"
        >
          <svg
            width="14"
            height="14"
            viewBox="0 0 24 24"
            fill="none"
            stroke="currentColor"
            stroke-width="3"
            stroke-linecap="round"
            stroke-linejoin="round"
          >
            <path d="M5 12.5l4.5 4.5L19 7.5" />
          </svg>
        </span>
        <span
          ><b class="font-semibold">Profil gespeichert</b><br /><span class="text-sm text-fg-2"
            >Erledigt</span
          ></span
        >
      </li>
      <li class="flex items-start gap-2.5">
        <span
          class="mt-0.5 flex size-6 shrink-0 items-center justify-center rounded-full border-2 border-fg bg-surface"
          aria-hidden="true"
        >
          <svg
            width="12"
            height="12"
            viewBox="0 0 24 24"
            fill="none"
            stroke="currentColor"
            stroke-width="2.6"
            stroke-linecap="round"
          >
            <path d="M12 6v6l4 2" />
          </svg>
        </span>
        <span
          ><b class="font-semibold">Passende Menschen werden gesucht</b><br /><span
            class="text-sm text-fg-2"
            data-testid="last-checked"
            >Läuft · {{ checked }}</span
          ></span
        >
      </li>
      <li class="flex items-start gap-2.5">
        <span
          class="mt-0.5 flex size-6 shrink-0 items-center justify-center rounded-full border-2 border-line bg-surface text-[13px] font-semibold text-fg-2"
          aria-hidden="true"
          >3</span
        >
        <span><b class="font-semibold text-fg-2">Gruppe entsteht</b></span>
      </li>
    </ol>

    <RouterLink
      to="/onboarding/interests"
      class="inline-flex min-h-11 items-center font-semibold underline"
      >Interessen anpassen</RouterLink
    >
  </WCard>
</template>
