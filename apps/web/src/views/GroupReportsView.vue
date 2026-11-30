<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { RouterLink, useRoute } from 'vue-router'
import { toApiProblem } from '@weeoo/api-client'
import type { ModerationDecision, ModerationReport } from '@weeoo/models'
import { WAlert, WBadge, WButton, WCard, WDialog, WTextarea } from '@weeoo/ui'
import { dateFormat } from '@weeoo/i18n'
import { t } from '@/i18n'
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
const copy = computed<
  Record<
    ModerationDecision,
    {
      title: (name: string) => string
      effect: string
      button: string
      done: (name: string) => string
    }
  >
>(() => ({
  Warn: {
    title: (name) => t('gr.warnTitle', { name }),
    effect: t('gr.warnEffect'),
    button: t('gr.warnButton'),
    done: (name) => t('gr.warnDone', { name }),
  },
  Remove: {
    title: (name) => t('gr.removeTitle', { name }),
    effect: t('gr.removeEffect'),
    button: t('gr.removeButton'),
    done: (name) => t('gr.removeDone', { name }),
  },
  Dismiss: {
    title: () => t('gr.dismissTitle'),
    effect: t('gr.dismissEffect'),
    button: t('gr.dismissButton'),
    done: () => t('gr.dismissDone'),
  },
}))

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
    notice.value = copy.value[current.action].done(current.report.reportedName)
    await load()
  } catch (e) {
    dialogError.value = toFormError(e).message
  } finally {
    sending.value = false
  }
}

const statusLabel = computed(() => ({
  Open: t('gr.statusOpen'),
  Reviewed: t('gr.statusReviewed'),
  Closed: t('gr.statusClosed'),
}))

function when(iso: string) {
  return dateFormat({ dateStyle: 'medium', timeStyle: 'short' }).format(
    new Date(iso.endsWith('Z') ? iso : `${iso}Z`),
  )
}

onMounted(load)
</script>

<template>
  <div class="mx-auto max-w-2xl">
    <RouterLink
      :to="`/groups/${groupId}`"
      class="mb-4 inline-flex min-h-11 items-center text-sm font-semibold underline"
    >
      {{ t('gr.back') }}
    </RouterLink>
    <h1 class="mb-1 text-3xl font-bold tracking-tight">{{ t('gr.title') }}</h1>
    <p class="mb-6 text-fg-2">
      {{ t('gr.intro') }}
    </p>

    <p v-if="loading" class="text-fg-2" role="status">{{ t('gr.loading') }}</p>
    <WAlert v-else-if="denied" data-testid="denied">{{ t('gr.denied') }}</WAlert>

    <template v-else>
      <WAlert v-if="error" class="mb-4">{{ error }}</WAlert>
      <WAlert v-if="notice" variant="success" class="mb-4">{{ notice }}</WAlert>

      <h2 class="mb-3 text-lg font-semibold">{{ t('gr.open', { count: open.length }) }}</h2>
      <p v-if="open.length === 0" class="mb-6 text-fg-2" data-testid="no-open">
        {{ t('gr.noOpen') }}
      </p>
      <ul v-else class="mb-8 flex flex-col gap-3" data-testid="open-reports">
        <li v-for="report in open" :key="report.id">
          <WCard :data-testid="`report-${report.id}`">
            <div class="flex flex-wrap items-center gap-2">
              <p class="min-w-0 flex-1 font-semibold">{{ report.reportedName }}</p>
              <WBadge variant="warning">{{ reasonLabel(report.reason) }}</WBadge>
            </div>
            <p class="mt-1 text-sm text-fg-2">
              {{ t('gr.reportedBy', { name: report.reporterName, when: when(report.createdAt) }) }}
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
                {{ t('gr.reportedMessage', { name: report.reportedName }) }}
                <span v-if="report.messageSentAt" class="font-normal text-fg-2"
                  >· {{ when(report.messageSentAt) }}</span
                >
              </p>
              <p class="mt-1 text-[15px] break-words whitespace-pre-wrap">
                {{ report.messageText }}
              </p>
              <p class="mt-1 text-xs text-fg-2" data-testid="message-source">
                {{ report.messageSource === 'Direct' ? t('gr.fromDirect') : t('gr.fromGroup') }}
              </p>
            </blockquote>
            <p v-if="!report.reportedRole" class="mt-2 text-sm text-fg-2">
              {{ t('gr.notInGroup') }}
            </p>
            <p v-else-if="!report.canAct" class="mt-2 text-sm text-fg-2">
              {{ t('gr.cannotAct') }}
            </p>

            <div class="mt-3 flex flex-wrap gap-2">
              <WButton
                v-if="report.canAct"
                variant="secondary"
                data-testid="warn"
                @click="ask(report, 'Warn')"
              >
                {{ t('gr.warnButton') }}
              </WButton>
              <WButton
                v-if="report.canAct"
                variant="danger"
                data-testid="remove"
                @click="ask(report, 'Remove')"
              >
                {{ t('gr.removeButton') }}
              </WButton>
              <WButton variant="ghost" data-testid="dismiss" @click="ask(report, 'Dismiss')">{{
                t('gr.dismissButton')
              }}</WButton>
            </div>
          </WCard>
        </li>
      </ul>

      <template v-if="decided.length > 0">
        <h2 class="mb-3 text-lg font-semibold">{{ t('gr.decided', { count: decided.length }) }}</h2>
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
        <WTextarea v-model="note" :label="t('gr.note')" :maxlength="500" :rows="2" />
      </template>
      <template #actions>
        <WButton
          variant="secondary"
          data-autofocus
          data-testid="decision-cancel"
          @click="pending = null"
        >
          {{ t('common.cancel') }}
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
