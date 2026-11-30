<script setup lang="ts">
import { onMounted, ref } from 'vue'
import { useRouter } from 'vue-router'
import { WAlert, WButton, WOption } from '@weeoo/ui'
import OnboardingLayout from '@/components/OnboardingLayout.vue'
import { t } from '@/i18n'
import { catalogText } from '@/lib/catalog'
import { toFormError } from '@/lib/errors'
import { useMatchingStore } from '@/stores/matching'

const matching = useMatchingStore()
const router = useRouter()

const selected = ref(new Set<number>())
const loading = ref(true)
const saving = ref(false)
const error = ref<string | null>(null)

onMounted(async () => {
  try {
    await Promise.all([matching.loadCatalog(), matching.loadProfile()])
    selected.value = new Set(matching.profile?.goalIds ?? [])
  } catch (e) {
    error.value = toFormError(e).message
  } finally {
    loading.value = false
  }
})

function toggle(id: number, on: boolean) {
  const next = new Set(selected.value)
  if (on) next.add(id)
  else next.delete(id)
  selected.value = next
}

async function next() {
  saving.value = true
  error.value = null
  try {
    await matching.saveGoals([...selected.value])
    await router.push({ name: 'onboarding-preferences' })
  } catch (e) {
    error.value = toFormError(e).message
  } finally {
    saving.value = false
  }
}

function skip() {
  // Überspringen ändert nichts an bereits gespeicherten Zielen.
  return router.push({ name: 'onboarding-preferences' })
}
</script>

<template>
  <OnboardingLayout
    :step="2"
    optional
    back-to="/onboarding/interests"
    :title="t('onb.goalsTitle')"
    :subtitle="t('onb.goalsSubtitle')"
  >
    <p v-if="loading" class="text-fg-2" role="status">{{ t('onb.goalsLoading') }}</p>
    <WAlert v-if="error">{{ error }}</WAlert>

    <div v-if="!loading" class="flex flex-col gap-2.5">
      <WOption
        v-for="goal in matching.goalCatalog"
        :key="goal.id"
        :title="catalogText(goal.name)"
        :description="catalogText(goal.description)"
        :model-value="selected.has(goal.id)"
        @update:model-value="toggle(goal.id, $event)"
      />
    </div>

    <template #actions>
      <WButton block :loading="saving" @click="next">{{ t('common.next') }}</WButton>
      <WButton variant="ghost" block :disabled="saving" @click="skip">{{ t('onb.skip') }}</WButton>
    </template>
  </OnboardingLayout>
</template>
