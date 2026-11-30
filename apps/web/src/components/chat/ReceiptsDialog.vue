<script setup lang="ts">
import { ref, watch } from 'vue'
import { t } from '@/i18n'
import type { MessageReceipts } from '@weeoo/models'
import { WAlert, WAvatar, WButton, WDialog } from '@weeoo/ui'
import { toFormError } from '@/lib/errors'
import { api } from '@/services/api'
import ChatIcon from './ChatIcon.vue'

const props = defineProps<{ conversationId: string; seq: number | null }>()
const emit = defineEmits<{ close: [] }>()

const receipts = ref<MessageReceipts | null>(null)
const error = ref<string | null>(null)
const loading = ref(false)

watch(
  () => props.seq,
  async (seq) => {
    receipts.value = null
    error.value = null
    if (seq === null) return
    loading.value = true
    try {
      receipts.value = await api.chat.receipts(props.conversationId, seq)
    } catch (e) {
      error.value = toFormError(e).message
    } finally {
      loading.value = false
    }
  },
  { immediate: true },
)
</script>

<template>
  <WDialog
    :open="seq !== null"
    :title="t('receipts.title', { count: receipts?.readBy.length ?? '…' })"
    @close="emit('close')"
  >
    <p v-if="loading" role="status">{{ t('common.loading') }}</p>
    <WAlert v-else-if="error">{{ error }}</WAlert>
    <template v-else-if="receipts">
      <section v-if="receipts.readBy.length > 0" :aria-label="t('receipts.read')">
        <h3
          class="mb-1 flex items-center gap-1.5 text-xs font-bold tracking-wide text-fg-2 uppercase"
        >
          <ChatIcon name="checks" :size="16" class="text-info-fg" :label="t('receipts.read')" />
          {{ t('receipts.read') }}
        </h3>
        <ul class="mb-3">
          <li
            v-for="person in receipts.readBy"
            :key="person.userId"
            class="flex min-h-12 items-center gap-3"
          >
            <WAvatar :name="person.displayName" :size="36" />
            <span class="font-semibold text-fg">{{ person.displayName }}</span>
          </li>
        </ul>
      </section>
      <section v-if="receipts.deliveredOnly.length > 0" :aria-label="t('receipts.deliveredOnly')">
        <h3
          class="mb-1 flex items-center gap-1.5 text-xs font-bold tracking-wide text-fg-2 uppercase"
        >
          <ChatIcon name="checks" :size="16" label="Zugestellt" />
          {{ t('receipts.deliveredOnly') }}
        </h3>
        <ul class="mb-3">
          <li
            v-for="person in receipts.deliveredOnly"
            :key="person.userId"
            class="flex min-h-12 items-center gap-3"
          >
            <WAvatar :name="person.displayName" :size="36" />
            <span class="font-semibold text-fg">{{ person.displayName }}</span>
          </li>
        </ul>
      </section>
      <p v-if="receipts.pendingCount > 0" class="text-sm">
        {{ t('receipts.pending', { count: receipts.pendingCount }) }}
      </p>
    </template>
    <template #actions>
      <WButton variant="secondary" data-autofocus @click="emit('close')">{{
        t('common.close')
      }}</WButton>
    </template>
  </WDialog>
</template>
