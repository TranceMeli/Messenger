<script setup lang="ts">
type Shape = [tag: 'path' | 'circle' | 'rect', attrs: Record<string, string>]

// Symbole mit abgerundeten Linien, wie in den Mockups. Jedes Symbol bekommt entweder einen Text oder ist verborgen.
const icons = {
  check: [['path', { d: 'M5 12l5 5L20 7' }]],
  checks: [['path', { d: 'M2 12l5 5L17 7M13 15l2 2L23 7' }]],
  clock: [
    ['circle', { cx: '12', cy: '12', r: '9' }],
    ['path', { d: 'M12 7v5l3 2' }],
  ],
  alert: [
    ['circle', { cx: '12', cy: '12', r: '9' }],
    ['path', { d: 'M12 8v5M12 16.2v.3' }],
  ],
  lock: [
    ['rect', { x: '5', y: '11', width: '14', height: '9', rx: '2' }],
    ['path', { d: 'M8 11V8a4 4 0 0 1 8 0v3' }],
  ],
  bellOff: [
    ['path', { d: 'M18 8a6 6 0 0 0-9.3-5M6 6c0 7-3 9-3 9h12M10.3 21a2 2 0 0 0 3.4 0M2 2l20 20' }],
  ],
  back: [['path', { d: 'M15 5l-7 7 7 7' }]],
  send: [['path', { d: 'M4 12l16-8-6 16-3-7z' }]],
  down: [['path', { d: 'M12 5v14M6 13l6 6 6-6' }]],
  moon: [['path', { d: 'M20 14.5A8 8 0 0 1 9.5 4 8 8 0 1 0 20 14.5z' }]],
  eyeOff: [
    [
      'path',
      {
        d: 'M3 3l18 18M10.6 6.1A9.6 9.6 0 0 1 12 6c6 0 10 6 10 6a17 17 0 0 1-3.2 3.7M6.5 7.6C3.9 9.4 2 12 2 12s4 7 10 7c1.5 0 2.9-.4 4.1-1M9.9 9.9a3 3 0 0 0 4.2 4.2',
      },
    ],
  ],
  wifiOff: [
    [
      'path',
      {
        d: 'M2 8.8a15 15 0 0 1 4-2.5M22 8.8a15 15 0 0 0-8-3.7M5 12.9a10 10 0 0 1 3-1.9M19 12.9a10 10 0 0 0-5-2.7M8.5 16.4a5 5 0 0 1 7 0M12 20v.01M3 3l18 18',
      },
    ],
  ],
  info: [
    ['circle', { cx: '12', cy: '12', r: '9' }],
    ['path', { d: 'M12 11v5M12 7.5v.5' }],
  ],
  chat: [['path', { d: 'M4 5h16v11H9l-5 4z' }]],
} satisfies Record<string, Shape[]>

const props = withDefaults(
  defineProps<{ name: keyof typeof icons; size?: number; label?: string }>(),
  {
    size: 18,
    label: undefined,
  },
)
</script>

<template>
  <svg
    :width="size"
    :height="size"
    viewBox="0 0 24 24"
    fill="none"
    stroke="currentColor"
    stroke-width="2"
    stroke-linecap="round"
    stroke-linejoin="round"
    :role="label ? 'img' : undefined"
    :aria-label="label"
    :aria-hidden="label ? undefined : 'true'"
  >
    <component
      :is="shape[0]"
      v-for="(shape, index) in icons[props.name]"
      :key="index"
      v-bind="shape[1]"
    />
  </svg>
</template>
