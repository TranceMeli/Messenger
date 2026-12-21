<script setup lang="ts">
defineProps<{ label: string; description?: string }>()
const model = defineModel<boolean>({ default: false })
</script>

<template>
  <button
    type="button"
    role="switch"
    :aria-checked="model"
    class="w-toggle flex min-h-11 w-full items-center gap-3 rounded-md py-2 text-left"
    @click="model = !model"
  >
    <span class="flex-1">
      <span class="block text-sm font-medium text-fg">{{ label }}</span>
      <span v-if="description" class="block text-xs text-fg-2">{{ description }}</span>
    </span>
    <span class="w-toggle-track" aria-hidden="true" />
  </button>
</template>

<style scoped>
/* Schalter mit gedrehtem Quadrat als Knauf. Alle Farben kommen aus den Design-Tokens (hell und dunkel). */
.w-toggle-track {
  position: relative;
  display: inline-block;
  flex-shrink: 0;
  box-sizing: border-box;
  width: 67px;
  height: 32px;
  border-radius: 24px;
  background: var(--wo-surface-3);
  border: 1px solid var(--wo-fg-3);
  box-shadow:
    inset 0 0.1em 0.03em rgb(0 0 0 / 15%),
    inset 0 0.1em 0.3em rgb(0 0 0 / 20%);
  transition: 0.2s ease-in;
}
.w-toggle-track::after {
  content: '';
  position: absolute;
  top: 5px;
  left: 7px;
  z-index: 2;
  box-sizing: border-box;
  width: 18px;
  height: 18px;
  transform: rotate(45deg);
  background: var(--wo-fg-3);
  border-left: 0.07em solid var(--wo-fg-2);
  border-bottom: 0.07em solid var(--wo-fg-2);
  box-shadow:
    0 0.16em 0.01em var(--wo-fg-2),
    0 0.12em 0.3em rgb(0 0 0 / 35%),
    0.12em 0.15em 0.2em rgb(0 0 0 / 20%);
  transition: 0.5s cubic-bezier(0.52, -0.41, 0.55, 1.46);
}
.w-toggle[aria-checked='true'] .w-toggle-track {
  background: var(--wo-primary-soft);
  border-color: var(--wo-select-border);
}
.w-toggle[aria-checked='true'] .w-toggle-track::after {
  background: var(--wo-primary);
  border-left: none;
  border-right: 0.07em solid var(--brand-honey-400);
  border-bottom: 0.07em solid var(--brand-honey-400);
  box-shadow:
    0 0.16em 0.01em var(--wo-primary-pressed),
    0 0.12em 0.3em rgb(185 130 18 / 60%),
    -0.12em 0.15em 0.2em rgb(0 0 0 / 20%);
  transform: translateX(35px) rotate(45deg);
}
.w-toggle:focus-visible .w-toggle-track {
  outline: 2px solid var(--wo-focus);
  outline-offset: 2px;
}
@media (prefers-reduced-motion: reduce) {
  .w-toggle-track,
  .w-toggle-track::after {
    transition: none;
  }
}
</style>
