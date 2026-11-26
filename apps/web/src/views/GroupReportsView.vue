<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { RouterLink, useRoute } from 'vue-router'
import { toApiProblem } from '@weeoo/api-client'
import type { ModerationDecision, ModerationReport } from '@weeoo/models'
import { WAlert, WBadge, WButton, WCard, WDialog, WTextarea } from '@weeoo/ui'
import { toFormError } from '@/lib/errors'
import { reasonLabel } from '@/lib/reportReasons'
import { api } from '@/services/api'

const route = useRoute()
const groupId = String(route.params.id)

const reports = ref<ModerationReport[]>([])
const loading = ref(true)
const denied = ref(false)
const error = ref<string | null>(null)
const notice = ref<string | null>(null)

const open = computed(() => reports.value.filter((r) => r.status === 'Open'))
const decided = computed(() => reports.value.filter((r) => r.status !== 'Open'))

interface Pending {
  report: ModerationReport
  action: ModerationDecision
}
const pending = ref<Pending | null>(null)
const note = ref('')
const sending = ref(false)
const dialogError = ref<string | null>(null)

// Was die Entscheidung für die gemeldete Person bedeutet, steht vor dem Bestätigen im Dialog.
const copy: Record<
  ModerationDecision,
  {
    title: (name: string) => string
    effect: string
    button: string
    done: (name: string) => string
  }
> = {
  Warn: {
    title: (n) => `${n} verwarnen?`,
    effect:
      'Die Person bleibt in der Gruppe und sieht einen Hinweis auf die Verwarnung. Wer gemeldet hat und was geschrieben wurde, bleibt verborgen.',
    button: 'Verwarnen',
    done: (n) => `${n} wurde verwarnt.`,
  },
  Remove: {
    title: (n) => `${n} aus der Gruppe entfernen?`,
    effect:
      'Die Person verliert den Zugang zur Gruppe und wird ihr nie wieder automatisch zugeordnet. Sie sieht einen Hinweis auf die Entfernung. Weitere offene Meldungen gegen sie werden mit erledigt.',
    button: 'Entfernen',
    done: (n) => `${n} wurde aus der Gruppe entfernt.`,
  },
  Dismiss: {
    title: () => 'Meldung abweisen?',
    effect:
      'Es passiert nichts mit der gemeldeten Person, sie erfährt nicht von der Meldung. Die Entscheidung wird protokolliert.',
    button: 'Abweisen',
    done: () => 'Die Meldung wurde abgewiesen.',
  },
}

function ask(report: ModerationReport, action: ModerationDecision) {
  pending.value = { report, action }
  note.value = ''
  dialogError.value = null
}

async function load() {
  try {
    reports.value = await api.moderation.reports(groupId)
  } catch (e) {
    const status = toApiProblem(e).status
    if (status === 403 || status === 404) denied.value = true
    else error.value = toFormError(e).message
  } finally {
    loading.value = false
  }
}

async function confirm() {
  const current = pending.value
  if (!current) return
  sending.value = true
  dialogError.value = null
  try {
    await api.moderation.decide(
      groupId,
      current.report.id,
      current.action,
      note.value.trim() || null,
    )
    pending.value = null
    notice.value = copy[current.action].done(current.report.reportedName)
    await load()
  } catch (e) {
    dialogError.value = toFormError(e).message
  } finally {
    sending.value = false
  }
}

const statusLabel = { Open: 'Offen', Reviewed: 'Geprüft', Closed: 'Entschieden' } as const

function when(iso: string) {
  return new Date(iso.endsWith('Z') ? iso : `${iso}Z`).toLocaleString('de-DE', {
    dateStyle: 'medium',
    timeStyle: 'short',
  })
}

onMounted(load)
</script>

<template>
  <div class="mx-auto max-w-2xl">
    <RouterLink
      :to="`/groups/${groupId}`"
      class="mb-4 inline-flex min-h-11 items-center text-sm font-semibold underline"
    >
      ← Zur Gruppe
    </RouterLink>
    <h1 class="mb-1 text-3xl font-bold tracking-tight">Meldungen</h1>
    <p class="mb-6 text-fg-2">
      Nur Moderatoren und Admins dieser Gruppe sehen das. Die gemeldete Person erfährt weder, wer
      gemeldet hat, noch was geschrieben wurde.
    </p>

    <p v-if="loading" class="text-fg-2" role="status">Meldungen werden geladen …</p>
    <WAlert v-else-if="denied" data-testid="denied"
      >Diese Seite ist für dich nicht verfügbar.</WAlert
    >

    <template v-else>
      <WAlert v-if="error" class="mb-4">{{ error }}</WAlert>
      <WAlert v-if="notice" variant="success" class="mb-4">{{ notice }}</WAlert>

      <h2 class="mb-3 text-lg font-semibold">Offen ({{ open.length }})</h2>
      <p v-if="open.length === 0" class="mb-6 text-fg-2" data-testid="no-open">
        Keine offenen Meldungen.
      </p>
      <ul v-else class="mb-8 flex flex-col gap-3" data-testid="open-reports">
        <li v-for="report in open" :key="report.id">
          <WCard :data-testid="`report-${report.id}`">
            <div class="flex flex-wrap items-center gap-2">
              <p class="min-w-0 flex-1 font-semibold">{{ report.reportedName }}</p>
              <WBadge variant="warning">{{ reasonLabel(report.reason) }}</WBadge>
            </div>
            <p class="mt-1 text-sm text-fg-2">
              Gemeldet von {{ report.reporterName }} · {{ when(report.createdAt) }}
            </p>
            <p v-if="report.details" class="mt-2 whitespace-pre-line text-[15px]">
              {{ report.details }}
            </p>
            <blockquote
              v-if="report.messageText"
              class="mt-3 rounded-md border-l-4 border-primary bg-surface-2 px-3 py-2"
              data-testid="reported-message"
            >
              <p class="text-xs font-bold text-fg">
                Gemeldete Nachricht von {{ report.reportedName }}
                <span v-if="report.messageSentAt" class="font-normal text-fg-2"
                  >· {{ when(report.messageSentAt) }}</span
                >
              </p>
              <p class="mt-1 text-[15px] break-words whitespace-pre-wrap">
                {{ report.messageText }}
              </p>
              <p class="mt-1 text-xs text-fg-2" data-testid="message-source">
                {{
                  report.messageSource === 'Direct'
                    ? 'Aus einer privaten Unterhaltung. Die meldende Person hat nur diese Nachricht geteilt.'
                    : 'Aus dem Gruppenchat. Text zum Zeitpunkt der Meldung.'
                }}
              </p>
            </blockquote>
            <p v-if="!report.reportedRole" class="mt-2 text-sm text-fg-2">
              Die Person ist nicht mehr in der Gruppe. Du kannst die Meldung abweisen.
            </p>
            <p v-else-if="!report.canAct" class="mt-2 text-sm text-fg-2">
              Gegen diese Person kannst du nichts unternehmen, du kannst die Meldung nur abweisen.
            </p>

            <div class="mt-3 flex flex-wrap gap-2">
              <WButton
                v-if="report.canAct"
                variant="secondary"
                data-testid="warn"
                @click="ask(report, 'Warn')"
              >
                Verwarnen
              </WButton>
              <WButton
                v-if="report.canAct"
                variant="danger"
                data-testid="remove"
                @click="ask(report, 'Remove')"
              >
                Entfernen
              </WButton>
              <WButton variant="ghost" data-testid="dismiss" @click="ask(report, 'Dismiss')"
                >Abweisen</WButton
              >
            </div>
          </WCard>
        </li>
      </ul>

      <template v-if="decided.length > 0">
        <h2 class="mb-3 text-lg font-semibold">Entschieden ({{ decided.length }})</h2>
        <ul class="flex flex-col gap-2" data-testid="decided-reports">
          <li
            v-for="report in decided"
            :key="report.id"
            class="rounded-md border border-line px-4 py-3 text-sm"
          >
            <span class="font-semibold">{{ report.reportedName }}</span>
            · {{ reasonLabel(report.reason) }} · {{ statusLabel[report.status] }} ·
            {{ when(report.createdAt) }}
          </li>
        </ul>
      </template>
    </template>

    <WDialog
      :open="pending !== null"
      :title="pending ? copy[pending.action].title(pending.report.reportedName) : ''"
      @close="pending = null"
    >
      <template v-if="pending">
        <p class="mb-4">{{ copy[pending.action].effect }}</p>
        <WAlert v-if="dialogError" class="mb-4">{{ dialogError }}</WAlert>
        <WTextarea
          v-model="note"
          label="Interne Notiz (freiwillig, nur für die Moderation)"
          :maxlength="500"
          :rows="2"
        />
      </template>
      <template #actions>
        <WButton
          variant="secondary"
          data-autofocus
          data-testid="decision-cancel"
          @click="pending = null"
        >
          Abbrechen
        </WButton>
        <WButton
          :variant="pending?.action === 'Remove' ? 'danger' : 'primary'"
          :loading="sending"
          data-testid="decision-confirm"
          @click="confirm"
        >
          {{ pending ? copy[pending.action].button : '' }}
        </WButton>
      </template>
    </WDialog>
  </div>
</template>
