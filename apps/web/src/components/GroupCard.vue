<script setup lang="ts">
import { computed } from 'vue'
import type { GroupSummary } from '@weeoo/models'
import { WAvatar, WBadge, WCard } from '@weeoo/ui'
import { describeReasons } from '@/lib/matchReasons'
import { topicStyle } from '@/lib/topics'

const props = defineProps<{ group: GroupSummary }>()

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
      <WBadge v-if="roleLabel" variant="primary">{{ roleLabel }}</WBadge>
    </div>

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
  </WCard>
</template>
