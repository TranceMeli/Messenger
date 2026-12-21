<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { toApiProblem } from '@weeoo/api-client'
import { dateFormat } from '@weeoo/i18n'
import type { AppReport, ModerationDecision } from '@weeoo/models'
import { WAlert, WBadge, WButton, WCard, WDialog, WTextarea } from '@weeoo/ui'
import { t } from '@/i18n'
import { toFormError } from '@/lib/errors'
import { reasonLabel } from '@/lib/reportReasons'
import { parseUtc } from '@/lib/time'
import { api } from '@/services/api'

/**
 * Das Moderationsteam der ganzen App (ADR-010) entscheidet Meldungen gegen Admins von Gruppen. Ob jemand dazugehört,
 * entscheidet der Server (er antwortet sonst mit 404). Die Seite blendet es nur sauber aus.
 */
const reports = ref<AppReport[]>([])
const loading = ref(true)
const denied = ref(false)
const error = ref<string | null>(null)
const notice = ref<string | null>(null)

const open = computed(() => reports.value.filter((r) => r.status === 'Open'))
const decided = computed(() => reports.value.filter((r) => r.status !== 'Open'))

interface Pending {
  report: AppReport
  action: ModerationDecision
}
const pending = ref<Pending | null>(null)
const note = ref('')
const sending = ref(false)
const dialogError = ref<string | null>(null)

// Was die Entscheidung bedeutet, steht vor dem Bestätigen im Dialog (dieselben Texte wie in der Gruppe).
const copy = computed(() => ({
  Warn: {
    title: (name: string) => t('gr.warnTitle', { name }),
    effect: t('gr.warnEffect'),
    button: t('gr.warnButton'),
    done: (name: string) => t('gr.warnDone', { name }),
  },
  Remove: {
    title: (name: string) => t('gr.removeTitle', { name }),
    effect: t('gr.removeEffect'),
    button: t('gr.removeButton'),
    done: (name: string) => t('gr.removeDone', { name }),
  },
  Dismiss: {
    title: () => t('gr.dismissTitle'),
    effect: t('gr.dismissEffect'),
    button: t('gr.dismissButton'),
    done: () => t('gr.dismissDone'),
  },
}))

function ask(report: AppReport, action: ModerationDecision) {
  pending.value = { report, action }
  note.value = ''
  dialogError.value = null
}

async function load() {
  try {
    reports.value = await api.moderation.appReports()
  } catch (e) {
    if (toApiProblem(e).status === 404) denied.value = true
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
    await api.moderation.decideApp(current.report.id, current.action, note.value.trim() || null)
    pending.value = null
    notice.value = copy.value[current.action].done(current.report.reportedName)
    await load()
  } catch (e) {
    dialogError.value = toFormError(e).message
  } finally {
    sending.value = false
  }
}

const when = (iso: string) =>
  dateFormat({ dateStyle: 'medium', timeStyle: 'short' }).format(parseUtc(iso))

onMounted(load)
</script>

<template>
  <div class="mx-auto max-w-2xl" data-testid="app-moderation">
    <h1 class="mb-1 text-3xl font-bold tracking-tight">{{ t('amod.title') }}</h1>
    <p class="mb-6 text-fg-2">{{ t('amod.intro') }}</p>

    <p v-if="loading" class="text-fg-2" role="status">{{ t('gr.loading') }}</p>
    <WAlert v-else-if="denied" data-testid="denied">{{ t('amod.denied') }}</WAlert>

    <template v-else>
      <WAlert v-if="error" class="mb-4">{{ error }}</WAlert>
      <WAlert v-if="notice" variant="success" class="mb-4">{{ notice }}</WAlert>

      <h2 class="mb-3 text-lg font-semibold">{{ t('amod.open', { count: open.length }) }}</h2>
      <p v-if="open.length === 0" class="mb-6 text-fg-2" data-testid="no-open">
        {{ t('amod.empty') }}
      </p>
      <ul v-else class="mb-8 flex flex-col gap-3" data-testid="open-reports">
        <li v-for="report in open" :key="report.id">
          <WCard :data-testid="`report-${report.id}`">
            <div class="flex flex-wrap items-center gap-2">
              <p class="min-w-0 flex-1 font-semibold">{{ report.reportedName }}</p>
              <WBadge variant="warning">{{ reasonLabel(report.reason) }}</WBadge>
            </div>
            <p class="mt-1 text-sm text-fg-2">{{ t('amod.group', { name: report.groupName }) }}</p>
            <p class="text-sm text-fg-2">
              {{ t('gr.reportedBy', { name: report.reporterName, when: when(report.createdAt) }) }}
            </p>
            <p v-if="report.details" class="mt-2 text-[15px] whitespace-pre-line">
              {{ report.details }}
            </p>
            <blockquote
              v-if="report.messageText"
              class="mt-3 rounded-md border-l-4 border-line bg-surface-2 p-3"
            >
              <p class="text-xs font-bold text-fg">
                {{ t('gr.reportedMessage', { name: report.reportedName }) }}
              </p>
              <p class="mt-1 text-[15px] break-words whitespace-pre-wrap">
                {{ report.messageText }}
              </p>
            </blockquote>

            <p v-if="!report.canAct" class="mt-2 text-sm text-fg-2">{{ t('gr.cannotAct') }}</p>
            <div v-else class="mt-3 flex flex-wrap gap-2">
              <WButton variant="secondary" data-testid="warn" @click="ask(report, 'Warn')">{{
                t('gr.warnButton')
              }}</WButton>
              <WButton variant="danger" data-testid="remove" @click="ask(report, 'Remove')">{{
                t('gr.removeButton')
              }}</WButton>
              <WButton variant="ghost" data-testid="dismiss" @click="ask(report, 'Dismiss')">{{
                t('gr.dismissButton')
              }}</WButton>
            </div>
          </WCard>
        </li>
      </ul>

      <template v-if="decided.length > 0">
        <h2 class="mb-3 text-lg font-semibold">
          {{ t('amod.decided', { count: decided.length }) }}
        </h2>
        <ul class="flex flex-col gap-2" data-testid="decided-reports">
          <li v-for="report in decided" :key="report.id" class="text-sm text-fg-2">
            <span class="font-semibold">{{ report.reportedName }}</span>
            · {{ report.groupName }} · {{ reasonLabel(report.reason) }} ·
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
        <WTextarea v-model="note" :label="t('gr.note')" :maxlength="500" :rows="2" />
      </template>
      <template #actions>
        <WButton variant="secondary" :disabled="sending" @click="pending = null">{{
          t('common.cancel')
        }}</WButton>
        <WButton
          :variant="pending?.action === 'Remove' ? 'danger' : 'primary'"
          :loading="sending"
          data-autofocus
          data-testid="confirm"
          @click="confirm"
        >
          {{ pending ? copy[pending.action].button : '' }}
        </WButton>
      </template>
    </WDialog>
  </div>
</template>
