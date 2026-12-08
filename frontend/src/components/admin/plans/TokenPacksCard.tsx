import { useCallback, useEffect, useState } from 'react'
import { useAgentPlan } from '../../../hooks/useAgentPlan'
import { useTokenPacks } from '../../../hooks/useTokenPacks'
import { AiConfigService } from '../../../Services/AiConfigService'
import { usePlanStore } from '../../../stores/usePlanStore'
import type { TokenQuotaInfo } from '../../../types/aiConfig'
import type { TokenPackPriceInfo } from '../../../types/payment'
import { formatTokens } from '../ai/quotaFormat'
import PaymentDialog from '../payments/PaymentDialog'
import { formatBrl, formatUsd } from '../payments/paymentFormat'
import Button from '../ui/Button'
import { Card, CardHeader, CardSection } from '../ui/Card'
import { ErrorState, LoadingState } from '../ui/States'
import { cx } from '../ui/cx'
import { formatTokenAmount } from './planFormat'

/** Pacotes da configuração (Plans:TokenPacks) enquanto o catálogo não chega. */
const FALLBACK_PACKS = [1_000_000, 5_000_000, 10_000_000]
const RECENT_LIMIT = 8
const PAYMENT_UNAVAILABLE = 'Pagamento indisponível no momento.'

interface TokenPacksCardProps {
  agentId: number
  /** Saldo atualizado depois de uma compra paga (atualiza o cartão de saldo). */
  onQuotaChange?: (quota: TokenQuotaInfo) => void
}

const formatDateTime = (iso: string) =>
  new Date(iso).toLocaleString('pt-BR', { dateStyle: 'short', timeStyle: 'short' })

/**
 * Tokens avulsos (features 028 e 032): créditos que somam ao saldo e não vencem na virada do mês.
 * Cada pacote mostra o preço em R$ (US$ na dica); "Comprar" abre o `PaymentDialog` e o crédito
 * entra só na confirmação do pagamento. Comprar é só para o dono (`canChange` do plano).
 */
const TokenPacksCard = ({ agentId, onQuotaChange }: TokenPacksCardProps) => {
  const { packs, loading, error, reload } = useTokenPacks(agentId)
  const { plan } = useAgentPlan(agentId)
  const catalog = usePlanStore((state) => state.catalog)
  const loadCatalog = usePlanStore((state) => state.loadCatalog)
  const [buying, setBuying] = useState<number | null>(null)

  useEffect(() => {
    loadCatalog()
  }, [loadCatalog])

  const isOwner = Boolean(plan?.canChange)
  const paymentsEnabled = Boolean(catalog?.payments?.enabled)
  const sizes = catalog?.tokenPacks?.length ? catalog.tokenPacks : FALLBACK_PACKS
  const priceOf = (tokens: number): TokenPackPriceInfo | undefined => catalog?.tokenPackPrices?.find((p) => p.tokens === tokens)

  const handlePaid = useCallback(() => {
    reload()
    AiConfigService.getQuota(agentId)
      .then((result) => {
        if (result.sucesso && result.dados) onQuotaChange?.(result.dados)
      })
      .catch(() => {
        // O saldo é recarregado na próxima visita; a compra já foi confirmada.
      })
  }, [agentId, onQuotaChange, reload])

  return (
    <Card aria-labelledby="ia-avulsos-titulo">
      <CardHeader
        titleId="ia-avulsos-titulo"
        icon="plus"
        title="Tokens avulsos"
        subtitle="Somam ao saldo e são usados depois dos tokens do plano. Não vencem."
      />

      <ul className="m-0 grid list-none grid-cols-1 gap-2.5 p-0 sm:grid-cols-3" aria-label="Pacotes de tokens avulsos">
        {sizes.map((tokens) => {
          const price = priceOf(tokens)
          const unavailable = price != null && !price.available
          const blockedReason = !paymentsEnabled ? PAYMENT_UNAVAILABLE : unavailable ? price?.unavailableReason ?? PAYMENT_UNAVAILABLE : null
          return (
            <li
              key={tokens}
              className={cx(
                'flex min-w-0 flex-col gap-2 rounded-xl border border-gray-200 p-3.5',
                unavailable && 'bg-gray-50',
              )}
            >
              <div>
                <b className="block font-brand text-[15px] font-semibold text-ink">{formatTokenAmount(tokens)}</b>
                <span className="text-[12px] text-ink-3">tokens</span>
              </div>
              <span
                className={cx('font-ui-mono text-[14px] font-semibold tabular-nums', unavailable ? 'text-ink-3' : 'text-ink')}
                title={price ? `${formatUsd(price.priceUsd)} (cotação fixa)` : undefined}
              >
                {price ? formatBrl(price.priceBrl) : '—'}
                {price && <span className="sr-only"> ({formatUsd(price.priceUsd)})</span>}
              </span>
              {unavailable && price?.unavailableReason && (
                <p className="m-0 text-[12px] text-ink-3">{price.unavailableReason}</p>
              )}
              {isOwner && (
                // O span carrega a dica: botões desabilitados não mostram title em todos os navegadores.
                <span title={blockedReason ?? undefined} className="mt-auto">
                  <Button
                    size="sm"
                    variant={blockedReason ? 'secondary' : 'primary'}
                    icon="card"
                    className="w-full"
                    onClick={() => setBuying(tokens)}
                    disabled={blockedReason != null || !price}
                    aria-label={`Comprar ${formatTokenAmount(tokens)} de tokens`}
                  >
                    Comprar
                  </Button>
                </span>
              )}
            </li>
          )
        })}
      </ul>

      {isOwner && catalog && !paymentsEnabled && (
        <p className="m-0 mt-2.5 text-[12.5px] text-ink-3">{PAYMENT_UNAVAILABLE}</p>
      )}
      {plan && !isOwner && (
        <p className="m-0 mt-2.5 text-[12.5px] text-ink-3">Só o dono do agente pode comprar tokens avulsos.</p>
      )}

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

      {buying != null && (
        <PaymentDialog
          mode={{ kind: 'tokens', agentId, tokens: buying }}
          onClose={() => setBuying(null)}
          onPaid={handlePaid}
        />
      )}
    </Card>
  )
}

export default TokenPacksCard
