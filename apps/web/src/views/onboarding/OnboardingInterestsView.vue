<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { useRouter } from 'vue-router'
import { MIN_INTERESTS } from '@weeoo/validation'
import { WAlert, WButton } from '@weeoo/ui'
import InterestPicker from '@/components/matching/InterestPicker.vue'
import InterestSuggest from '@/components/matching/InterestSuggest.vue'
import OnboardingLayout from '@/components/OnboardingLayout.vue'
import { t } from '@/i18n'
import { toFormError } from '@/lib/errors'
import { useMatchingStore } from '@/stores/matching'

const matching = useMatchingStore()
const router = useRouter()

const selected = ref(new Set<number>())
const loading = ref(true)
const saving = ref(false)
const error = ref<string | null>(null)

const count = computed(() => selected.value.size)
const canContinue = computed(() => count.value >= MIN_INTERESTS)
const missing = computed(() => MIN_INTERESTS - count.value)

onMounted(async () => {
  try {
    await Promise.all([matching.loadCatalog(), matching.loadProfile()])
    selected.value = new Set(matching.profile?.interestIds ?? [])
  } catch (e) {
    error.value = toFormError(e).message
  } finally {
    loading.value = false
  }
})

async function next() {
  if (!canContinue.value) return
  saving.value = true
  error.value = null
  try {
    await matching.saveInterests([...selected.value])
    await router.push({ name: 'onboarding-goals' })
  } catch (e) {
    error.value = toFormError(e).message
  } finally {
    saving.value = false
  }
}
</script>

<template>
  <OnboardingLayout
    :step="1"
    :title="t('onb.interestsTitle')"
    :subtitle="t('onb.interestsSubtitle', { min: MIN_INTERESTS })"
  >
    <p v-if="loading" class="text-fg-2" role="status">{{ t('onb.interestsLoading') }}</p>
    <WAlert v-if="error">{{ error }}</WAlert>

    <div v-if="!loading" class="flex flex-col gap-6">
      <InterestPicker v-model="selected" :categories="matching.interestCatalog" />
      <InterestSuggest />
    </div>

    <template #actions>
      <p
        class="flex items-center gap-2 text-sm font-semibold"
        :class="canContinue ? 'text-success-fg' : 'text-fg-2'"
        role="status"
      >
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
        >
          <circle cx="12" cy="12" r="9" />
          <path v-if="canContinue" d="M8 12.5l3 3 5-6" />
          <path v-else d="M12 8v5M12 16.2v.01" />
        </svg>
        <template v-if="canContinue">{{ t('onb.chosen', { count }) }}</template>
        <template v-else>{{
          t('onb.chosenMissing', { count, min: MIN_INTERESTS, missing })
        }}</template>
      </p>
      <WButton block :disabled="!canContinue" :loading="saving" @click="next">{{
        t('common.next')
      }}</WButton>
    </template>
  </OnboardingLayout>
</template>
