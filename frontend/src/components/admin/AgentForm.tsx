import { useState } from 'react'
import { Link } from 'react-router-dom'
import type { AgentInsertInfo } from '../../types/agent'
import Alert from './ui/Alert'
import Button, { ButtonLink } from './ui/Button'
import { Card, CardFooter, CardHeader } from './ui/Card'
import Checkbox from './ui/Checkbox'
import Field from './ui/Field'
import { Input, Textarea } from './ui/Input'

interface AgentFormProps {
  initialData?: AgentInsertInfo
  onSubmit: (data: AgentInsertInfo) => Promise<void>
  loading: boolean
  isEditing?: boolean
}

const EMPTY_AGENT: AgentInsertInfo = {
  name: '',
  description: null,
  collectName: false,
  collectEmail: false,
  collectPhone: false,
  telegramBotName: null,
  telegramBotToken: null,
}

/**
 * Formulário de criação/edição. Os dados iniciais valem na montagem: a página remonta o
 * formulário (key) quando o agente termina de carregar, em vez de copiar a prop num effect.
 * Prompt e modelo ficam na página "Modelos de IA" (feature 027).
 */
const AgentForm = ({ initialData, onSubmit, loading, isEditing = false }: AgentFormProps) => {
  const [formData, setFormData] = useState<AgentInsertInfo>(() => initialData ?? EMPTY_AGENT)

  const handleChange = (e: React.ChangeEvent<HTMLInputElement | HTMLTextAreaElement>) => {
    const { name, value, type } = e.target
    if (type === 'checkbox') {
      setFormData((prev) => ({ ...prev, [name]: (e.target as HTMLInputElement).checked }))
    } else {
      setFormData((prev) => ({ ...prev, [name]: value || null }))
    }
  }

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault()
    await onSubmit(formData)
  }

  return (
    <form onSubmit={handleSubmit} className="flex flex-col gap-5">
      <Card aria-labelledby="agente-identidade-titulo">
        <CardHeader
          titleId="agente-identidade-titulo"
          icon="bot"
          title="Identidade"
          subtitle="Como o agente se apresenta no painel e no chat."
        />
        <div className="grid grid-cols-1 gap-x-[18px] gap-y-4 md:grid-cols-2">
          <Field id="name" label="Nome do agente" required>
            <Input
              type="text"
              name="name"
              value={formData.name}
              onChange={handleChange}
              required
              placeholder="Ex.: Bia, Assistente de Vendas"
            />
          </Field>

          <Field id="description" label="Descrição" tag="opcional">
            <Textarea
              name="description"
              value={formData.description ?? ''}
              onChange={handleChange}
              rows={2}
              placeholder="Breve descrição do agente"
            />
          </Field>
        </div>
      </Card>

      {isEditing && (
        <Alert tone="info" icon="spark">
          Prompt e modelo ficam em{' '}
          <Link to="/admin/ai-models" className="font-medium underline">
            Modelos de IA
          </Link>
          .
        </Alert>
      )}

      <Card aria-labelledby="agente-coleta-titulo">
        <CardHeader
          titleId="agente-coleta-titulo"
          icon="user"
          title="Coleta de dados do visitante"
          subtitle="Selecione quais informações o agente deve solicitar antes de iniciar a conversa."
        />
        <fieldset className="m-0 min-w-0 border-0 p-0">
          <legend className="sr-only">Dados solicitados ao visitante</legend>
          <div className="flex flex-wrap gap-2.5">
            <Checkbox name="collectName" checked={formData.collectName} onChange={handleChange} label="Solicitar nome" />
            <Checkbox name="collectEmail" checked={formData.collectEmail} onChange={handleChange} label="Solicitar e-mail" />
            <Checkbox name="collectPhone" checked={formData.collectPhone} onChange={handleChange} label="Solicitar telefone" />
          </div>
        </fieldset>
        <CardFooter
          note={
            <>
              Campos com <span className="text-err">*</span> são obrigatórios.
            </>
          }
        >
          <ButtonLink to="/admin/agents">Cancelar</ButtonLink>
          <Button type="submit" variant="primary" loading={loading}>
            {loading ? 'Salvando...' : 'Salvar'}
          </Button>
        </CardFooter>
      </Card>

    </form>
  )
}

export default AgentForm
