<script setup lang="ts">
import { computed } from 'vue'

const props = withDefaults(
  defineProps<{
    variant?: 'primary' | 'secondary' | 'ghost' | 'danger'
    type?: 'button' | 'submit' | 'reset'
    loading?: boolean
    disabled?: boolean
    block?: boolean
  }>(),
  { variant: 'primary', type: 'button', loading: false, disabled: false, block: false },
)

const classes = computed(() => {
  const base =
    'w-btn relative isolate inline-flex min-h-11 items-center justify-center gap-2 rounded-md px-6 text-sm font-semibold tracking-wide uppercase transition-all duration-200 disabled:cursor-not-allowed disabled:opacity-60'
  const variants = {
    primary: 'bg-primary text-on-primary hover:bg-primary-hover active:bg-primary-pressed',
    secondary: 'border border-line bg-transparent text-fg hover:bg-surface-2',
    ghost: 'bg-transparent text-fg hover:bg-surface-2',
    danger: 'bg-danger text-white hover:opacity-90',
  }
  return [base, variants[props.variant], props.block ? 'w-full' : '']
})
</script>

<template>
  <button :type="type" :class="classes" :disabled="disabled || loading" :aria-busy="loading">
    <span
      v-if="loading"
      class="size-4 animate-spin rounded-full border-2 border-current border-t-transparent"
      aria-hidden="true"
    />
    <slot />
  </button>
</template>

<style scoped>
/* Button mit leicht abgerundeten Ecken und Hover-Effekt (Vorlage: codepen.io/avvign/pen/NVJzQW).
   Beim Überfahren hebt sich der Button an, und ein Ring in der Buttonfarbe weitet sich und blendet aus. */
.w-btn::after {
  content: '';
  position: absolute;
  inset: 0;
  z-index: -1;
  border-radius: inherit;
  background: inherit;
  transition: all 0.4s;
}
.w-btn:not(:disabled):hover {
  transform: translateY(-3px);
  box-shadow: 0 10px 20px rgb(0 0 0 / 0.2);
}
.w-btn:not(:disabled):hover::after {
  transform: scaleX(1.4) scaleY(1.6);
  opacity: 0;
}
.w-btn:not(:disabled):active {
  transform: translateY(-1px);
  box-shadow: 0 5px 10px rgb(0 0 0 / 0.2);
}
@media (prefers-reduced-motion: reduce) {
  .w-btn,
  .w-btn::after {
    transition: none;
  }
  .w-btn:not(:disabled):hover,
  .w-btn:not(:disabled):active {
    transform: none;
  }
  .w-btn:not(:disabled):hover::after {
    transform: none;
    opacity: 1;
  }
}
</style>
