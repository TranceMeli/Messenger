<script setup lang="ts">
import { ref, watch } from 'vue'
import { t } from '@/i18n'
import type { ReactionDetail } from '@weeoo/models'
import { WAlert, WAvatar, WButton, WDialog } from '@weeoo/ui'
import { toFormError } from '@/lib/errors'
import { reactionName } from '@/lib/reactions'
import { api } from '@/services/api'

/** „Wer hat reagiert?“ Die Liste kommt vom Server und lässt Personen weg, die man blockiert hat. */
const props = defineProps<{ conversationId: string; seq: number | null; meId?: string }>()
const emit = defineEmits<{ close: [] }>()

const groups = ref<ReactionDetail[] | null>(null)
const error = ref<string | null>(null)
const loading = ref(false)

watch(
  () => props.seq,
  async (seq) => {
    groups.value = null
    error.value = null
    if (seq === null) return
    loading.value = true
    try {
      groups.value = await api.chat.reactions(props.conversationId, seq)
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
  <WDialog :open="seq !== null" :title="t('reactions.title')" @close="emit('close')">
    <p v-if="loading" role="status">{{ t('common.loading') }}</p>
    <WAlert v-else-if="error">{{ error }}</WAlert>
    <template v-else-if="groups">
      <p v-if="groups.length === 0" data-testid="no-reactions">{{ t('reactions.none') }}</p>
      <section
        v-for="group in groups"
        :key="group.emoji"
        class="mb-3"
        :aria-label="`${reactionName(group.emoji)}, ${group.people.length}`"
        data-testid="reaction-group"
      >
        <h3 class="mb-1 flex items-center gap-1.5 text-sm font-bold text-fg">
          <span aria-hidden="true" class="text-lg">{{ group.emoji }}</span>
          {{ group.people.length }}
        </h3>
        <ul>
          <li
            v-for="person in group.people"
            :key="person.userId"
            class="flex min-h-12 items-center gap-3"
          >
            <WAvatar :name="person.displayName" :size="36" />
            <span class="font-semibold text-fg">{{
              person.userId === meId ? 'Du' : person.displayName
            }}</span>
          </li>
        </ul>
      </section>
    </template>
    <template #actions>
      <WButton variant="secondary" @click="emit('close')">{{ t('common.close') }}</WButton>
    </template>
  </WDialog>
</template>
