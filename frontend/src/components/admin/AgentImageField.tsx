import { useRef, useState } from 'react'
import { toast } from 'sonner'
import { useAgentPlan } from '../../hooks/useAgentPlan'
import { AgentImageService } from '../../Services/AgentImageService'
import { useAgentStore } from '../../stores/useAgentStore'
import type { AgentInfo } from '../../types/agent'
import AdminIcon from './AdminIcon'
import { agentHasFeature } from './plans/planFormat'
import Button from './ui/Button'
import { CardSection } from './ui/Card'
import { useConfirm } from './ui/useConfirm'

const MAX_BYTES = 2 * 1024 * 1024
const ACCEPTED_TYPES = ['image/png', 'image/jpeg', 'image/webp']
const TYPE_ERROR = 'Envie uma imagem PNG, JPG ou WebP.'
const SIZE_ERROR = 'A imagem deve ter até 2 MB.'
const ERROR_ID = 'agente-imagem-erro'

interface AgentImageFieldProps {
  agent: AgentInfo
}

/**
 * Imagem do agente no cartão de identidade (feature 028): prévia redonda de 72 px, enviar e
 * remover. Só aparece para o dono (`canChange` do plano) e com personalização no plano.
 * O servidor confere o tipo pelos bytes; aqui só evitamos o envio óbvio de arquivo errado.
 */
const AgentImageField = ({ agent }: AgentImageFieldProps) => {
  const { plan } = useAgentPlan(agent.agentId)
  const loadAgents = useAgentStore((state) => state.loadAgents)
  const inputRef = useRef<HTMLInputElement>(null)
  // undefined = ainda a do agente; null = removida; string = recém-enviada.
  const [imageUrl, setImageUrl] = useState<string | null | undefined>(undefined)
  const [error, setError] = useState<string | null>(null)
  const [busy, setBusy] = useState<'upload' | 'remove' | null>(null)
  const [confirm, confirmDialog] = useConfirm()

  if (!plan?.canChange || !agentHasFeature(agent, 'customBranding')) return null

  const current = imageUrl === undefined ? agent.imageUrl : imageUrl
  const hasImage = Boolean(current)

  const handleFile = async (file: File | undefined) => {
    if (!file) return
    if (!ACCEPTED_TYPES.includes(file.type)) {
      setError(TYPE_ERROR)
      return
    }
    if (file.size > MAX_BYTES) {
      setError(SIZE_ERROR)
      return
    }
    setError(null)
    setBusy('upload')
    try {
      const result = await AgentImageService.upload(agent.agentId, file)
      if (result.sucesso) {
        setImageUrl(result.dados?.imageUrl ?? null)
        toast.success('Imagem do agente atualizada.')
        await loadAgents()
      } else {
        setError(result.mensagem || 'Não foi possível enviar a imagem.')
      }
    } catch {
      setError('Erro de rede ao enviar a imagem.')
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
    setError(null)
    setBusy('remove')
    try {
      const result = await AgentImageService.remove(agent.agentId)
      if (result.sucesso) {
        setImageUrl(null)
        toast.success('Imagem removida.')
        await loadAgents()
      } else {
        setError(result.mensagem || 'Não foi possível remover a imagem.')
      }
    } catch {
      setError('Erro de rede ao remover a imagem.')
    } finally {
      setBusy(null)
    }
  }

  return (
    <CardSection>
      <div className="flex flex-wrap items-center gap-4">
        <img
          src={AgentImageService.resolveUrl(current)}
          alt={hasImage ? `Imagem de ${agent.name}` : 'Imagem padrão da Ava'}
          width={72}
          height={72}
          className="h-[72px] w-[72px] flex-none rounded-full bg-ava-50 object-cover ring-1 ring-gray-200"
        />
        <div className="flex min-w-0 flex-1 flex-col gap-1.5">
          <span className="flex items-center gap-1.5 text-[13px] font-medium text-ink">
            <AdminIcon name="image" className="h-4 w-4 text-ava-700" />
            Imagem do agente
          </span>
          <p className="m-0 text-[12.5px] text-ink-3">
            PNG, JPG ou WebP, até 2 MB. Aparece no chat do site, no widget e no painel.
            {!hasImage && ' Sem imagem, o chat usa a padrão da Ava.'}
          </p>
          {error && (
            <p id={ERROR_ID} role="alert" className="m-0 flex items-start gap-1.5 text-[12.5px] font-medium text-err">
              <AdminIcon name="alert" className="mt-0.5 h-3.5 w-3.5" />
              <span>{error}</span>
            </p>
          )}
        </div>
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
            aria-describedby={error ? ERROR_ID : undefined}
          >
            {busy === 'upload' ? 'Enviando...' : 'Enviar imagem'}
          </Button>
          {hasImage && (
            <Button variant="dangerGhost" icon="trash" onClick={handleRemove} loading={busy === 'remove'} disabled={busy != null}>
              {busy === 'remove' ? 'Removendo...' : 'Remover'}
            </Button>
          )}
        </div>
      </div>
      {confirmDialog}
    </CardSection>
  )
}

export default AgentImageField
