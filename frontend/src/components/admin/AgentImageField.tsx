import { useEffect, useRef, useState } from 'react'
import { toast } from 'sonner'
import { AgentImageService } from '../../Services/AgentImageService'
import { useAgentStore } from '../../stores/useAgentStore'
import type { AgentImagePreset, AgentInfo } from '../../types/agent'
import { FREE_PLAN_KEY } from '../../types/plan'
import AdminIcon from './AdminIcon'
import AgentImagePresetPicker from './AgentImagePresetPicker'
import PlanLock from './plans/PlanLock'
import { agentHasFeature } from './plans/planFormat'
import Button from './ui/Button'
import { CardSection } from './ui/Card'
import { useConfirm } from './ui/useConfirm'

const MAX_BYTES = 2 * 1024 * 1024
const ACCEPTED_TYPES = ['image/png', 'image/jpeg', 'image/webp']
const TYPE_ERROR = 'Envie uma imagem PNG, JPG ou WebP.'
const SIZE_ERROR = 'A imagem deve ter até 2 MB.'
const FILE_ERROR_ID = 'agente-imagem-erro'
const PRESET_ERROR_ID = 'agente-imagem-pronta-erro'
const PRESETS_TITLE_ID = 'agente-imagens-prontas-titulo'
/** Título da trava (contracts/ui.md); a linha do plano mínimo vem do `PlanLock`. */
const lockTitle = (agent: AgentInfo) =>
  agent.planKey === FREE_PLAN_KEY
    ? 'O plano Gratuito não inclui imagem personalizada.'
    : `O plano ${agent.planName || agent.planKey} não inclui imagem personalizada.`

interface AgentImageState {
  imageUrl: string | null
  imagePreset: string | null
}

interface PresetsState {
  items: AgentImagePreset[]
  status: 'loading' | 'ready' | 'error'
}

interface AgentImageFieldProps {
  agent: AgentInfo
}

const ErrorText = ({ id, children }: { id: string; children: string }) => (
  <p id={id} role="alert" className="m-0 flex items-start gap-1.5 text-[12.5px] font-medium text-err">
    <AdminIcon name="alert" className="mt-0.5 h-3.5 w-3.5 flex-none" />
    <span>{children}</span>
  </p>
)

/**
 * Imagem do agente no cartão de identidade (features 028 e 030): prévia redonda de 72 px com a legenda
 * da opção em uso, galeria de imagens prontas e envio de imagem própria.
 * - Dono com personalização no plano: escolhe, envia e remove.
 * - Membro não dono: só vê (galeria sem clique, sem botões).
 * - Plano sem personalização: imagem padrão, galeria esmaecida e a trava do plano.
 * O servidor confere o tipo pelos bytes; aqui só evitamos o envio óbvio de arquivo errado.
 */
const AgentImageField = ({ agent }: AgentImageFieldProps) => {
  const loadAgents = useAgentStore((state) => state.loadAgents)
  const inputRef = useRef<HTMLInputElement>(null)
  // undefined = ainda a do agente; depois de uma ação, o resultado dela.
  const [local, setLocal] = useState<AgentImageState | undefined>(undefined)
  const [presets, setPresets] = useState<PresetsState>({ items: [], status: 'loading' })
  const [fileError, setFileError] = useState<string | null>(null)
  const [presetError, setPresetError] = useState<string | null>(null)
  const [busy, setBusy] = useState<'upload' | 'remove' | 'preset' | null>(null)
  const [pendingPreset, setPendingPreset] = useState<string | null>(null)
  const [confirm, confirmDialog] = useConfirm()

  // A galeria é a mesma para todos os agentes: carrega uma vez por montagem.
  useEffect(() => {
    let alive = true
    AgentImageService.listPresets()
      .then((result) => {
        if (!alive) return
        setPresets(
          result.sucesso && result.dados
            ? { items: result.dados, status: 'ready' }
            : { items: [], status: 'error' },
        )
      })
      .catch(() => {
        if (alive) setPresets({ items: [], status: 'error' })
      })
    return () => {
      alive = false
    }
  }, [])

  const unlocked = agentHasFeature(agent, 'customBranding')
  const canEdit = agent.isOwner && unlocked
  const current: AgentImageState = local ?? { imageUrl: agent.imageUrl, imagePreset: agent.imagePreset ?? null }
  // Sem personalização no plano, vale a imagem padrão (a escolha fica guardada no servidor).
  const effective: AgentImageState = unlocked ? current : { imageUrl: null, imagePreset: null }
  const presetName = (key: string) => presets.items.find((preset) => preset.key === key)?.name
  const caption = effective.imagePreset
    ? (presetName(effective.imagePreset) ?? 'Imagem pronta')
    : effective.imageUrl
      ? 'Imagem própria'
      : 'Imagem padrão'
  const hasImage = Boolean(effective.imageUrl || effective.imagePreset)
  const hasOwnImage = Boolean(effective.imageUrl) && !effective.imagePreset
  const selected = pendingPreset ?? effective.imagePreset

  const handleSelectPreset = async (key: string) => {
    if (!canEdit || busy != null || key === current.imagePreset) return
    const name = presetName(key) ?? key
    if (hasOwnImage) {
      const ok = await confirm({
        title: `Trocar pela imagem da ${name}?`,
        message: 'A imagem que você enviou será descartada.',
        confirmLabel: 'Trocar',
        cancelLabel: 'Cancelar',
        tone: 'primary',
        icon: 'image',
      })
      if (!ok) return
    }
    setPresetError(null)
    setFileError(null)
    setBusy('preset')
    setPendingPreset(key)
    try {
      const result = await AgentImageService.selectPreset(agent.agentId, key)
      if (result.sucesso) {
        setLocal({ imageUrl: result.dados?.imageUrl ?? null, imagePreset: result.dados?.imagePreset ?? key })
        toast.success('Imagem do agente atualizada.')
        await loadAgents()
      } else {
        setPresetError(result.mensagem || 'Não foi possível trocar a imagem.')
      }
    } catch {
      setPresetError('Erro de rede ao trocar a imagem.')
    } finally {
      // Em caso de erro, a seleção volta à anterior.
      setPendingPreset(null)
      setBusy(null)
    }
  }

  const handleFile = async (file: File | undefined) => {
    if (!file) return
    if (!ACCEPTED_TYPES.includes(file.type)) {
      setFileError(TYPE_ERROR)
      return
    }
    if (file.size > MAX_BYTES) {
      setFileError(SIZE_ERROR)
      return
    }
    setFileError(null)
    setPresetError(null)
    setBusy('upload')
    try {
      const result = await AgentImageService.upload(agent.agentId, file)
      if (result.sucesso) {
        // A imagem própria desmarca a imagem pronta.
        setLocal({ imageUrl: result.dados?.imageUrl ?? null, imagePreset: null })
        toast.success('Imagem do agente atualizada.')
        await loadAgents()
      } else {
        setFileError(result.mensagem || 'Não foi possível enviar a imagem.')
      }
    } catch {
      setFileError('Erro de rede ao enviar a imagem.')
    } finally {
      setBusy(null)
      if (inputRef.current) inputRef.current.value = ''
    }
  }

  const handleRemove = async () => {
    const ok = await confirm({
      title: 'Remover a imagem do agente?',
      message: 'O chat volta a mostrar a imagem padrão da Ava. Você pode enviar outra quando quiser.',
      confirmLabel: 'Remover',
      icon: 'trash',
    })
    if (!ok) return
    setFileError(null)
    setPresetError(null)
    setBusy('remove')
    try {
      const result = await AgentImageService.remove(agent.agentId)
      if (result.sucesso) {
        setLocal({ imageUrl: null, imagePreset: null })
        toast.success('Imagem removida.')
        await loadAgents()
      } else {
        setFileError(result.mensagem || 'Não foi possível remover a imagem.')
      }
    } catch {
      setFileError('Erro de rede ao remover a imagem.')
    } finally {
      setBusy(null)
    }
  }

  return (
    <CardSection>
      <div className="flex flex-col gap-4">
        <div className="flex flex-wrap items-center gap-4">
          <img
            src={AgentImageService.resolveUrl(effective.imageUrl)}
            alt={hasImage ? `Imagem de ${agent.name}` : 'Imagem padrão da Ava'}
            width={72}
            height={72}
            className="h-[72px] w-[72px] flex-none rounded-full bg-ava-50 object-cover ring-1 ring-gray-200"
          />
          <div className="flex min-w-0 flex-1 flex-col gap-1">
            <span className="flex items-center gap-1.5 text-[13px] font-medium text-ink">
              <AdminIcon name="image" className="h-4 w-4 text-ava-700" />
              Imagem do agente
            </span>
            <span className="text-[13.5px] font-semibold text-ink" aria-live="polite">
              {caption}
            </span>
            <p className="m-0 text-[12.5px] text-ink-3">
              Aparece no chat do site, no widget e no painel.
              {!hasImage && ' Sem imagem, o chat usa a padrão da Ava.'}
            </p>
          </div>
        </div>

        <div className="flex flex-col gap-2">
          <span id={PRESETS_TITLE_ID} className="text-[13px] font-medium text-ink">
            Imagens prontas
          </span>
          {presets.status === 'loading' ? (
            <div className="flex gap-3" aria-hidden="true">
              {[0, 1].map((i) => (
                <span key={i} className="m-1 h-14 w-14 animate-pulse rounded-full bg-gray-100 motion-reduce:animate-none" />
              ))}
            </div>
          ) : presets.status === 'error' ? (
            <p className="m-0 text-[12.5px] text-ink-3">Não foi possível carregar as imagens prontas.</p>
          ) : (
            <AgentImagePresetPicker
              presets={presets.items}
              selected={selected}
              disabled={!canEdit}
              dimmed={!unlocked}
              busyKey={busy === 'preset' ? pendingPreset : null}
              labelledBy={PRESETS_TITLE_ID}
              describedBy={presetError ? PRESET_ERROR_ID : undefined}
              onSelect={handleSelectPreset}
            />
          )}
          {presetError && <ErrorText id={PRESET_ERROR_ID}>{presetError}</ErrorText>}
        </div>

        {!unlocked ? (
          <PlanLock agent={agent} feature="customBranding" title={lockTitle(agent)} compact />
        ) : !agent.isOwner ? (
          <p className="m-0 flex items-center gap-1.5 rounded-lg bg-gray-50 px-3 py-2 text-[12.5px] text-ink-2">
            <AdminIcon name="lock" className="h-3.5 w-3.5 flex-none" />
            Só o dono do agente troca a imagem.
          </p>
        ) : (
          <div className="flex flex-col gap-2">
            <span className="text-[13px] font-medium text-ink">Ou envie a sua</span>
            <p className="m-0 text-[12.5px] text-ink-3">PNG, JPG ou WebP, até 2 MB.</p>
            <div className="flex flex-wrap gap-2">
              <input
                ref={inputRef}
                type="file"
                accept={ACCEPTED_TYPES.join(',')}
                className="sr-only"
                tabIndex={-1}
                aria-hidden="true"
                onChange={(e) => handleFile(e.target.files?.[0])}
              />
              <Button
                icon="upload"
                onClick={() => inputRef.current?.click()}
                loading={busy === 'upload'}
                disabled={busy != null}
                aria-describedby={fileError ? FILE_ERROR_ID : undefined}
              >
                {busy === 'upload' ? 'Enviando...' : 'Enviar imagem'}
              </Button>
              {hasImage && (
                <Button
                  variant="dangerGhost"
                  icon="trash"
                  onClick={handleRemove}
                  loading={busy === 'remove'}
                  disabled={busy != null}
                >
                  {busy === 'remove' ? 'Removendo...' : 'Remover'}
                </Button>
              )}
            </div>
            {fileError && <ErrorText id={FILE_ERROR_ID}>{fileError}</ErrorText>}
          </div>
        )}
      </div>
      {confirmDialog}
    </CardSection>
  )
}

export default AgentImageField
