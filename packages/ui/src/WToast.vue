<script setup lang="ts">
import { createTranslator } from '@weeoo/i18n'
import { onBeforeUnmount, onMounted } from 'vue'

const t = createTranslator({ de: { close: 'Hinweis schließen' }, en: { close: 'Dismiss notice' } })

const props = withDefaults(
  defineProps<{
    message: string
    /** Beschriftung der Aktion, z. B. „Rückgängig“. Ohne Angabe gibt es keinen Knopf. */
    actionLabel?: string
    /** Anzeigedauer in Millisekunden. Mit Aktion bewusst länger, damit man sie in Ruhe erreicht. 0 = bleibt stehen. */
    duration?: number
  }>(),
  { actionLabel: undefined, duration: 6000 },
)
const emit = defineEmits<{ action: []; dismiss: [] }>()

let timer: ReturnType<typeof setTimeout> | undefined
onMounted(() => {
  if (props.duration > 0) timer = setTimeout(() => emit('dismiss'), props.duration)
})
onBeforeUnmount(() => clearTimeout(timer))
</script>

<template>
  <div
    role="status"
    class="flex items-center gap-3 rounded-md bg-navy-900 px-4 py-3 text-sm text-white shadow-lg"
  >
    <!-- role=status: Screenreader lesen die Meldung vor, ohne den Fokus zu stehlen. -->
    <span class="flex-1">{{ message }}</span>
    <button
      v-if="actionLabel"
      type="button"
      class="min-h-11 rounded-md px-3 font-semibold text-primary underline-offset-2 hover:underline"
      @click="emit('action')"
    >
      {{ actionLabel }}
    </button>
    <button
      type="button"
      class="grid size-11 place-items-center rounded-md hover:bg-white/10"
      :aria-label="t('close')"
      @click="emit('dismiss')"
    >
      <svg
        width="16"
        height="16"
        viewBox="0 0 24 24"
        fill="none"
        stroke="currentColor"
        stroke-width="2.4"
        stroke-linecap="round"
        aria-hidden="true"
      >
        <path d="M6 6l12 12M18 6L6 18" />
      </svg>
    </button>
  </div>
</template>
