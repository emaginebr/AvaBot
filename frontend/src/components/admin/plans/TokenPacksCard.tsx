import { useEffect } from 'react'
import { toast } from 'sonner'
import { useAgentPlan } from '../../../hooks/useAgentPlan'
import { useTokenPacks } from '../../../hooks/useTokenPacks'
import { usePlanStore } from '../../../stores/usePlanStore'
import type { TokenQuotaInfo } from '../../../types/aiConfig'
import { formatTokens } from '../ai/quotaFormat'
import Button from '../ui/Button'
import { Card, CardHeader, CardSection } from '../ui/Card'
import { ErrorState, LoadingState } from '../ui/States'
import { useConfirm } from '../ui/useConfirm'
import { formatTokenAmount } from './planFormat'

/** Pacotes da configuração (Plans:TokenPacks) enquanto o catálogo não chega. */
const FALLBACK_PACKS = [1_000_000, 5_000_000, 10_000_000]
const RECENT_LIMIT = 8

interface TokenPacksCardProps {
  agentId: number
  /** Saldo devolvido pela API depois de adicionar (atualiza o cartão de saldo). */
  onQuotaChange?: (quota: TokenQuotaInfo) => void
}

const formatDateTime = (iso: string) =>
  new Date(iso).toLocaleString('pt-BR', { dateStyle: 'short', timeStyle: 'short' })

/**
 * Tokens avulsos (feature 028): créditos que somam ao saldo e não vencem na virada do mês.
 * Comprar é só para o dono (`canChange` do plano); os membros veem a lista.
 */
const TokenPacksCard = ({ agentId, onQuotaChange }: TokenPacksCardProps) => {
  const { packs, loading, error, adding, add, reload } = useTokenPacks(agentId)
  const { plan } = useAgentPlan(agentId)
  const catalog = usePlanStore((state) => state.catalog)
  const loadCatalog = usePlanStore((state) => state.loadCatalog)
  const [confirm, confirmDialog] = useConfirm()

  useEffect(() => {
    loadCatalog()
  }, [loadCatalog])

  const sizes = catalog?.tokenPacks?.length ? catalog.tokenPacks : FALLBACK_PACKS
  const canBuy = Boolean(plan?.canChange)

  const handleAdd = async (tokens: number) => {
    const ok = await confirm({
      title: `Adicionar ${formatTokenAmount(tokens)} de tokens avulsos?`,
      message: 'Nesta fase não há cobrança. Os tokens avulsos entram no saldo na hora e não vencem na virada do mês.',
      confirmLabel: 'Adicionar',
      tone: 'primary',
      icon: 'plus',
      iconTone: 'ava',
    })
    if (!ok) return
    const result = await add(tokens)
    if (result.sucesso) {
      toast.success('Tokens adicionados.')
      if (result.dados) onQuotaChange?.(result.dados)
    } else {
      toast.error(result.mensagem || 'Não foi possível adicionar os tokens.')
    }
  }

  return (
    <Card aria-labelledby="ia-avulsos-titulo">
      <CardHeader
        titleId="ia-avulsos-titulo"
        icon="plus"
        title="Tokens avulsos"
        subtitle="Somam ao saldo e são usados depois dos tokens do plano. Não vencem."
      />

      {canBuy ? (
        <div className="flex flex-wrap gap-2.5" role="group" aria-label="Pacotes de tokens avulsos">
          {sizes.map((tokens) => (
            <Button
              key={tokens}
              icon="plus"
              onClick={() => handleAdd(tokens)}
              loading={adding === tokens}
              disabled={adding != null}
            >
              {formatTokenAmount(tokens)}
            </Button>
          ))}
        </div>
      ) : plan ? (
        <p className="m-0 text-[12.5px] text-ink-3">Só o dono do agente pode adicionar tokens avulsos.</p>
      ) : null}

      <CardSection>
        <h3 className="m-0 mb-2.5 text-sm font-semibold text-ink">Últimos pacotes</h3>
        {loading ? (
          <LoadingState label="Carregando pacotes…" rows={2} rowClassName="h-9" />
        ) : error ? (
          <ErrorState title="Não foi possível carregar os pacotes." description={error} onRetry={reload} />
        ) : packs.length === 0 ? (
          <p className="m-0 text-[12.5px] text-ink-3">Nenhum pacote adicionado.</p>
        ) : (
          <ul className="m-0 flex list-none flex-col p-0 text-[13px]">
            {packs.slice(0, RECENT_LIMIT).map((pack, index) => (
              <li
                key={`${pack.createdAt}|${index}`}
                className="flex flex-wrap items-center justify-between gap-2 border-b border-gray-100 py-2 last:border-b-0"
              >
                <b className="font-semibold text-ink">+{formatTokens(pack.tokens)} tokens</b>
                <span className="text-[12.5px] text-ink-3">
                  {pack.addedBy ? `${pack.addedBy} · ` : ''}
                  <span className="font-ui-mono tabular-nums">{formatDateTime(pack.createdAt)}</span>
                </span>
              </li>
            ))}
          </ul>
        )}
      </CardSection>
      {confirmDialog}
    </Card>
  )
}

export default TokenPacksCard
