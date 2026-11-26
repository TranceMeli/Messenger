<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { useRouter } from 'vue-router'
import { MIN_INTERESTS } from '@weeoo/validation'
import { WAlert, WButton, WChip } from '@weeoo/ui'
import OnboardingLayout from '@/components/OnboardingLayout.vue'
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

function toggle(id: number, on: boolean) {
  // Neues Set, damit Vue die Änderung sicher erkennt.
  const next = new Set(selected.value)
  if (on) next.add(id)
  else next.delete(id)
  selected.value = next
}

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
    title="Was begeistert dich?"
    :subtitle="`Wähle mindestens ${MIN_INTERESTS} Interessen. Du kannst sie später jederzeit ändern.`"
  >
    <p v-if="loading" class="text-fg-2" role="status">Interessen werden geladen …</p>
    <WAlert v-if="error">{{ error }}</WAlert>

    <div v-if="!loading" class="flex flex-col gap-5">
      <section v-for="category in matching.interestCatalog" :key="category.id">
        <h2 class="mb-2 text-sm font-semibold text-fg-2">{{ category.name }}</h2>
        <div class="flex flex-wrap gap-2">
          <WChip
            v-for="interest in category.interests"
            :key="interest.id"
            :label="interest.name"
            :model-value="selected.has(interest.id)"
            @update:model-value="toggle(interest.id, $event)"
          />
        </div>
      </section>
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
        <template v-if="canContinue">{{ count }} gewählt</template>
        <template v-else
          >{{ count }} von mindestens {{ MIN_INTERESTS }} gewählt. Noch
          {{ missing }} fehlen.</template
        >
      </p>
      <WButton block :disabled="!canContinue" :loading="saving" @click="next">Weiter</WButton>
    </template>
  </OnboardingLayout>
</template>
