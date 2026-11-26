<script setup lang="ts">
import { computed } from 'vue'

const props = withDefaults(
  defineProps<{
    name: string
    /** Personen sind rund, Gruppen abgerundet quadratisch (Design System, Abschnitt 7). */
    shape?: 'circle' | 'rounded'
    size?: number
    /** Eigene Farben, z. B. die Themenfarbe einer Gruppe. Ohne Angabe gilt die Honey/Navy-Variante. */
    background?: string
    foreground?: string
  }>(),
  { shape: 'circle', size: 40 },
)

const initials = computed(() => {
  const parts = props.name.trim().split(/\s+/).filter(Boolean)
  if (parts.length === 0) return '?'
  const first = parts[0]?.[0] ?? ''
  const last = parts.length > 1 ? (parts[parts.length - 1]?.[0] ?? '') : ''
  return (first + last).toUpperCase()
})

// Standard-Avatar in der Honey/Navy-Farbwelt. Die Variante ergibt sich stabil aus dem Namen.
const variant = computed(() => {
  if (props.background) return ''
  let hash = 0
  for (const char of props.name) hash = (hash * 31 + char.charCodeAt(0)) >>> 0
  return hash % 2 === 0 ? 'bg-navy-800 text-honey-300' : 'bg-honey-300 text-navy-900'
})

const style = computed(() => ({
  width: `${props.size}px`,
  height: `${props.size}px`,
  fontSize: `${Math.round(props.size * 0.38)}px`,
  ...(props.background ? { backgroundColor: props.background, color: props.foreground } : {}),
}))
</script>

<template>
  <span
    class="inline-flex shrink-0 items-center justify-center font-semibold select-none"
    :class="[variant, shape === 'circle' ? 'rounded-full' : 'rounded-lg']"
    :style="style"
    role="img"
    :aria-label="name"
  >
    {{ initials }}
  </span>
</template>
