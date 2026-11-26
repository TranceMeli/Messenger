<script setup lang="ts">
import { computed, onMounted, ref, useId } from 'vue'
import type { SuggestionOutcome } from '@weeoo/models'
import { WAlert, WButton, WInput } from '@weeoo/ui'
import { toFormError } from '@/lib/errors'
import { useMatchingStore } from '@/stores/matching'

/**
 * „Fehlt etwas?“ – eigene Interessen vorschlagen (ADR-006). Ein Vorschlag ist nur für die vorschlagende Person
 * sichtbar und hat kein Gewicht, bis genug andere dasselbe vorschlagen. Das sagt der Baustein jedes Mal dazu,
 * damit niemand denkt, sein Interesse zähle schon.
 */
const matching = useMatchingStore()
const formId = useId()

const open = ref(false)
const categoryId = ref<number | null>(null)
const name = ref('')
const sending = ref(false)
const error = ref<string | null>(null)
const result = ref<{ outcome: SuggestionOutcome; name: string } | null>(null)

const categories = computed(() => matching.interestCatalog)
const categoryNames = computed(
  () => new Map(matching.interestCatalog.map((c) => [c.id, c.name] as const)),
)

// Die Liste der eigenen Vorschläge ist eine Zugabe: Wenn sie nicht lädt, bleibt die Auswahl nutzbar.
onMounted(() => matching.loadSuggestions().catch(() => undefined))

const messages: Record<SuggestionOutcome, (n: string) => string> = {
  Created: (n) =>
    `Danke! „${n}“ wird geprüft. Sobald genug Mitglieder es vorschlagen, erscheint es für alle.`,
  Supported: (n) =>
    `Danke! „${n}“ wurde schon vorgeschlagen. Mit deinem Vorschlag ist es der Freigabe näher.`,
  Approved: (n) => `„${n}“ ist jetzt für alle verfügbar. Du findest es oben in der Auswahl.`,
  AlreadyExists: (n) => `„${n}“ gibt es schon. Wähle es oben aus.`,
  AlreadyPending: (n) => `Du hast „${n}“ schon vorgeschlagen. Es wird noch geprüft.`,
}

async function submit() {
  const categoryChoice = categoryId.value ?? categories.value[0]?.id
  if (categoryChoice === undefined) return
  sending.value = true
  error.value = null
  result.value = null
  try {
    const outcome = await matching.suggestInterest(categoryChoice, name.value)
    result.value = { outcome: outcome.outcome, name: outcome.interest.name }
    // Bei einem Fehler bleibt der Text stehen, damit man ihn verbessern kann. Nur ein Erfolg leert das Feld.
    name.value = ''
  } catch (e) {
    const form = toFormError(e)
    error.value = form.fields.name ?? form.fields.Name ?? form.message
  } finally {
    sending.value = false
  }
}
</script>

<template>
  <section class="flex flex-col gap-3" aria-label="Interesse vorschlagen">
    <div>
      <button
        type="button"
        class="inline-flex min-h-11 items-center font-semibold underline"
        :aria-expanded="open"
        :aria-controls="`${formId}-form`"
        @click="open = !open"
      >
        Fehlt etwas? Interesse vorschlagen
      </button>
    </div>

    <form
      v-if="open"
      :id="`${formId}-form`"
      class="flex flex-col gap-3 rounded-lg border border-line bg-surface-2 p-4"
      novalidate
      @submit.prevent="submit"
    >
      <p class="text-sm text-fg-2">
        Dein Vorschlag ist erst nur für dich sichtbar. Schlagen mehrere Mitglieder dasselbe vor,
        erscheint es für alle.
      </p>

      <div class="flex flex-col gap-1.5">
        <label :for="`${formId}-category`" class="text-sm font-semibold">Kategorie</label>
        <select
          :id="`${formId}-category`"
          :value="categoryId ?? categories[0]?.id"
          class="min-h-11 rounded-md border border-line bg-surface px-3 text-base text-fg"
          @change="categoryId = Number(($event.target as HTMLSelectElement).value)"
        >
          <option v-for="c in categories" :key="c.id" :value="c.id">{{ c.name }}</option>
        </select>
      </div>

      <WInput
        v-model="name"
        label="Name des Interesses"
        :maxlength="60"
        hint="Zum Beispiel „Brettspiele“. Bis zu 60 Zeichen."
        :error="error"
      />

      <WAlert v-if="result" variant="success">{{ messages[result.outcome](result.name) }}</WAlert>

      <div>
        <WButton type="submit" :loading="sending" :disabled="name.trim().length === 0"
          >Vorschlagen</WButton
        >
      </div>
    </form>

    <div v-if="matching.mySuggestions.length > 0">
      <h3 class="mb-1.5 text-sm font-semibold text-fg-2">Deine Vorschläge</h3>
      <ul class="flex flex-wrap gap-2" data-testid="my-suggestions">
        <li
          v-for="s in matching.mySuggestions"
          :key="s.id"
          class="inline-flex min-h-9 items-center gap-2 rounded-full border-2 border-dashed border-line px-3.5 text-[15px]"
        >
          {{ s.name }}
          <!-- Als Text, nicht nur durch den gestrichelten Rand: Der Zustand darf nie nur an der Form hängen. -->
          <span class="text-xs text-fg-2"
            >Wird geprüft · {{ categoryNames.get(s.categoryId) ?? '' }}</span
          >
        </li>
      </ul>
    </div>
  </section>
</template>
