<script setup lang="ts">
import { nextTick, onMounted, ref } from 'vue'
import { locale } from '@weeoo/i18n'
import { EMOJI_GROUPS } from '@/lib/emojis'
import { t } from '@/i18n'

/**
 * Die Emoji-Auswahl. Ein Tipp fügt das Zeichen ein, die Auswahl bleibt offen für weitere. Per Tastatur: Tab wechselt
 * zwischen Reitern und Raster, Pfeiltasten bewegen sich im Raster, Esc schließt. Jedes Zeichen hat einen Namen
 * in der gewählten Sprache für Screenreader.
 */
const emit = defineEmits<{ pick: [emoji: string]; close: [] }>()

const COLUMNS = 6
const active = ref(EMOJI_GROUPS[0]!.id)
const grid = ref<HTMLElement | null>(null)

const group = () => EMOJI_GROUPS.find((g) => g.id === active.value) ?? EMOJI_GROUPS[0]!

function buttons(): HTMLElement[] {
  return Array.from(grid.value?.querySelectorAll<HTMLElement>('button') ?? [])
}

function onGridKeydown(event: KeyboardEvent) {
  const step: Record<string, number> = {
    ArrowRight: 1,
    ArrowLeft: -1,
    ArrowDown: COLUMNS,
    ArrowUp: -COLUMNS,
  }
  const delta = step[event.key]
  if (delta === undefined) return
  event.preventDefault()
  const items = buttons()
  const index = items.indexOf(document.activeElement as HTMLElement)
  items[Math.min(items.length - 1, Math.max(0, index + delta))]?.focus()
}

function onKeydown(event: KeyboardEvent) {
  if (event.key === 'Escape') {
    event.stopPropagation()
    emit('close')
  }
}

async function choose(id: string) {
  active.value = id
  await nextTick()
  buttons()[0]?.focus()
}

onMounted(() => buttons()[0]?.focus())
</script>

<template>
  <div
    class="w-[19.5rem] rounded-lg border border-line bg-elevated p-2 shadow-lg"
    role="dialog"
    :aria-label="t('composer.emoji')"
    data-testid="emoji-picker"
    @keydown="onKeydown"
  >
    <div class="mb-1 flex gap-1" role="tablist" :aria-label="t('emoji.categories')">
      <button
        v-for="g in EMOJI_GROUPS"
        :key="g.id"
        type="button"
        role="tab"
        class="grid size-11 place-items-center rounded-md text-xl hover:bg-surface-2 focus-visible:bg-surface-2"
        :class="
          active === g.id ? 'bg-primary-soft outline-2 -outline-offset-2 outline-select-border' : ''
        "
        :aria-selected="active === g.id"
        :aria-label="g.label[locale]"
        :data-testid="`emoji-tab-${g.id}`"
        @click="choose(g.id)"
      >
        <span aria-hidden="true">{{ g.icon }}</span>
      </button>
    </div>
    <div
      ref="grid"
      class="grid grid-cols-6 gap-0.5"
      role="group"
      :aria-label="group().label[locale]"
      data-testid="emoji-grid"
      @keydown="onGridKeydown"
    >
      <button
        v-for="item in group().emojis"
        :key="item.char"
        type="button"
        class="grid size-11 place-items-center rounded-md text-2xl hover:bg-surface-2 focus-visible:bg-surface-2"
        :aria-label="item.name[locale]"
        :data-testid="`emoji-${item.char}`"
        @click="emit('pick', item.char)"
      >
        <span aria-hidden="true">{{ item.char }}</span>
      </button>
    </div>
  </div>
</template>
