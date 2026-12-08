import { toast } from 'sonner'

/** Copia o texto e avisa por toast (o texto copiado nunca vai para o console). */
export const copyWithToast = async (text: string, successMessage: string) => {
  try {
    await navigator.clipboard.writeText(text)
    toast.success(successMessage)
  } catch {
    toast.error('Não foi possível copiar. Selecione o texto e copie manualmente.')
  }
}
