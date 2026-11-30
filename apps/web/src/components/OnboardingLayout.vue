<script setup lang="ts">
import { RouterLink } from 'vue-router'
import { t } from '@/i18n'
import { WStepProgress } from '@weeoo/ui'

defineProps<{
  step: number
  total?: number
  title: string
  subtitle: string
  optional?: boolean
  /** Ziel des Zurück-Links. Auf dem ersten Schritt gibt es keinen. */
  backTo?: string
}>()
</script>

<template>
  <div class="mx-auto flex max-w-xl flex-col gap-5">
    <div>
      <div class="mb-3 flex min-h-11 items-center gap-3">
        <RouterLink
          v-if="backTo"
          :to="backTo"
          class="inline-flex size-11 items-center justify-center rounded-md text-fg hover:bg-surface-2"
          :aria-label="t('onboarding.back')"
        >
          <svg
            width="24"
            height="24"
            viewBox="0 0 24 24"
            fill="none"
            stroke="currentColor"
            stroke-width="2"
            stroke-linecap="round"
            stroke-linejoin="round"
            aria-hidden="true"
          >
            <path d="M15 5l-7 7 7 7" />
          </svg>
        </RouterLink>
        <span class="text-sm font-semibold text-fg-2">
          {{ t('onboarding.step', { step, total: total ?? 3 })
          }}<template v-if="optional">{{ t('onboarding.optional') }}</template>
        </span>
      </div>
      <WStepProgress :current="step" :total="total ?? 3" />
    </div>

    <div>
      <h1 class="text-[28px] leading-tight font-bold tracking-tight">{{ title }}</h1>
      <p class="mt-2 text-fg-2">{{ subtitle }}</p>
    </div>

    <slot />

    <div class="sticky bottom-0 -mx-4 flex flex-col gap-2 border-t border-divider bg-app px-4 py-4">
      <slot name="actions" />
    </div>
  </div>
</template>
