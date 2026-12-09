import { useEffect } from 'react'
import { useAgentPlan } from '../../../hooks/useAgentPlan'
import { useTokenPacks } from '../../../hooks/useTokenPacks'
import { usePlanStore } from '../../../stores/usePlanStore'
import type { TokenPackPriceInfo } from '../../../types/payment'
import { formatTokens } from '../ai/quotaFormat'
import { checkoutUrl } from '../payments/checkout/checkoutParams'
import type { CheckoutOrigin } from '../payments/checkout/checkoutParams'
import { formatBrl, formatUsd } from '../payments/paymentFormat'
import Alert from '../ui/Alert'
import Button, { ButtonLink } from '../ui/Button'
import { Card, CardHeader, CardSection } from '../ui/Card'
import { ErrorState, LoadingState } from '../ui/States'
import { cx } from '../ui/cx'
import { formatTokenAmount } from './planFormat'

const RECENT_LIMIT = 8
const PAYMENT_UNAVAILABLE = 'Pagamento indisponível no momento.'
const TITLE_ID = 'tokens-comprar-titulo'
/** Feature 033: validade de um pacote comprado. */
const TOKEN_VALIDITY_NOTE = 'Válidos por 30 dias a partir da confirmação do pagamento.'

interface TokenPacksCardProps {
  agentId: number
  /** Página de onde o checkout foi aberto (o "Voltar" do checkout retorna para ela). */
  origin?: Extract<CheckoutOrigin, 'ia' | 'tokens'>
  /** Lista "Últimos pacotes" (some na página "Tokens de IA", que já tem a tabela de lotes). */
  showRecent?: boolean
}

const formatDateTime = (iso: string) =>
  new Date(iso).toLocaleString('pt-BR', { dateStyle: 'short', timeStyle: 'short' })

/**
 * Compra de tokens (features 028, 032 e 033): cada pacote vira um lote válido por 30 dias a partir
 * da confirmação do pagamento. Cada pacote mostra o preço em R$ (US$ na dica); "Comprar" leva ao
 * checkout em página e o crédito entra só na confirmação (o saldo é relido ao voltar). Comprar é só
 * para o dono (`canChange` do plano).
 */
const TokenPacksCard = ({ agentId, origin = 'ia', showRecent = true }: TokenPacksCardProps) => {
  const { plan } = useAgentPlan(agentId)
  const catalog = usePlanStore((state) => state.catalog)
  const loadCatalog = usePlanStore((state) => state.loadCatalog)
  const catalogError = usePlanStore((state) => state.error)

  useEffect(() => {
    loadCatalog()
  }, [loadCatalog])

  const isOwner = Boolean(plan?.canChange)
  const paymentsEnabled = Boolean(catalog?.payments?.enabled)
  // Feature 035: os pacotes vêm só do catálogo (`GET /plans`, hoje 2, 5 e 10 milhões), sem lista fixa.
  const sizes = catalog?.tokenPacks ?? []
  const priceOf = (tokens: number): TokenPackPriceInfo | undefined => catalog?.tokenPackPrices?.find((p) => p.tokens === tokens)

  return (
    <Card as="section" aria-labelledby={TITLE_ID} className="min-w-0">
      <CardHeader titleId={TITLE_ID} icon="card" title="Comprar tokens" subtitle={TOKEN_VALIDITY_NOTE} />

      {!catalog ? (
        catalogError ? (
          <ErrorState title="Não foi possível carregar os pacotes." description={catalogError} onRetry={() => loadCatalog(true)} />
        ) : (
          <LoadingState label="Carregando pacotes…" rows={1} rowClassName="h-28" />
        )
      ) : sizes.length === 0 ? (
        <p className="m-0 text-[12.5px] text-ink-3">Nenhum pacote disponível no momento.</p>
      ) : (
      <ul className="m-0 grid list-none grid-cols-1 gap-2.5 p-0 sm:grid-cols-3" aria-label="Pacotes de tokens">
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
              {isOwner &&
                (blockedReason != null || !price ? (
                  // O span carrega a dica: botões desabilitados não mostram title em todos os navegadores.
                  <span title={blockedReason ?? undefined} className="mt-auto">
                    <Button
                      size="sm"
                      variant="secondary"
                      icon="card"
                      className="w-full"
                      disabled
                      aria-label={`Comprar ${formatTokenAmount(tokens)} de tokens`}
                    >
                      Comprar
                    </Button>
                  </span>
                ) : (
                  <ButtonLink
                    to={checkoutUrl({ tipo: 'tokens', agente: agentId, tokens, origem: origin })}
                    size="sm"
                    variant="primary"
                    icon="card"
                    className="mt-auto w-full"
                    aria-label={`Comprar ${formatTokenAmount(tokens)} de tokens`}
                  >
                    Comprar
                  </ButtonLink>
                ))}
            </li>
          )
        })}
      </ul>
      )}

      {isOwner && catalog && !paymentsEnabled && (
        <p className="m-0 mt-2.5 text-[12.5px] text-ink-3">{PAYMENT_UNAVAILABLE}</p>
      )}
      {plan && !isOwner && (
        <Alert tone="info" icon="lock" className="mt-3">
          Só o dono do agente pode comprar tokens.
        </Alert>
      )}

      {showRecent && <RecentPacks agentId={agentId} />}
    </Card>
  )
}

/** "Últimos pacotes" (carregado só quando a lista aparece). */
const RecentPacks = ({ agentId }: { agentId: number }) => {
  const { packs, loading, error, reload } = useTokenPacks(agentId)

  return (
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
  )
}

export default TokenPacksCard
