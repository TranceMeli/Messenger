<script setup lang="ts">
import type { Reaction } from '@weeoo/models'
import { t } from '@/i18n'
import { reactionName } from '@/lib/reactions'

/**
 * Die Reaktionen unter einer Nachricht. Ein Tipp setzt oder entfernt die eigene. Wo man nicht reagieren darf
 * (schreibgeschützter Chat), sind sie nur Anzeige. „Von mir“ steht nie nur als Farbe da: Es gibt zusätzlich einen Rand
 * und den Text für Screenreader.
 */
defineProps<{ reactions: Reaction[]; interactive: boolean; align?: 'start' | 'end' }>()
const emit = defineEmits<{ toggle: [emoji: string] }>()
</script>

<template>
  <ul
    class="mt-1 flex flex-wrap gap-1.5"
    :class="align === 'end' ? 'justify-end' : 'justify-start'"
    :aria-label="t('reactions.label')"
    data-testid="reactions"
  >
    <li v-for="r in reactions" :key="r.emoji">
      <button
        type="button"
        class="inline-flex h-8 items-center gap-1 rounded-full border px-2.5 text-[13px] font-semibold disabled:cursor-default"
        :class="
          r.mine
            ? 'border-2 border-select-border bg-primary-soft text-primary-soft-fg'
            : 'border-line bg-surface text-fg'
        "
        :disabled="!interactive"
        :aria-pressed="r.mine"
        :aria-label="
          t(r.mine ? 'reactions.chipMine' : 'reactions.chip', {
            name: reactionName(r.emoji),
            count: r.count,
          })
        "
        :data-testid="`reaction-${r.emoji}`"
        @click="emit('toggle', r.emoji)"
      >
        <span aria-hidden="true" class="text-[15px]">{{ r.emoji }}</span>
        <span aria-hidden="true">{{ r.count }}</span>
      </button>
    </li>
  </ul>
</template>
