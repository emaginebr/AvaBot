import { useState } from 'react'

/** Cor do agente (`--ava-primary`, feature 039), com o azul padrão como reserva. */
const INPUT_CLASS =
  'w-full px-3 py-2 border border-gray-300 rounded-md focus:outline-none focus:ring-2 focus:ring-[color:var(--ava-primary,#3668fc)]'

interface UserDataFormProps {
  fields: string[]
  onSubmit: (data: { name?: string; email?: string; phone?: string }) => void
}

const UserDataForm = ({ fields, onSubmit }: UserDataFormProps) => {
  const [name, setName] = useState('')
  const [email, setEmail] = useState('')
  const [phone, setPhone] = useState('')

  const handleSubmit = (e: React.FormEvent) => {
    e.preventDefault()
    onSubmit({
      ...(fields.includes('name') ? { name } : {}),
      ...(fields.includes('email') ? { email } : {}),
      ...(fields.includes('phone') ? { phone } : {}),
    })
  }

  return (
    <form onSubmit={handleSubmit} className="space-y-4 max-w-sm mx-auto">
      <p className="text-center text-gray-600 mb-4">Por favor, preencha seus dados para iniciar:</p>

      {fields.includes('name') && (
        <input type="text" placeholder="Seu nome" value={name} onChange={e => setName(e.target.value)} required
          className={INPUT_CLASS} />
      )}
      {fields.includes('email') && (
        <input type="email" placeholder="Seu e-mail" value={email} onChange={e => setEmail(e.target.value)} required
          className={INPUT_CLASS} />
      )}
      {fields.includes('phone') && (
        <input type="tel" placeholder="Seu telefone" value={phone} onChange={e => setPhone(e.target.value)} required
          className={INPUT_CLASS} />
      )}

      <button
        type="submit"
        className="w-full px-4 py-2 rounded-md bg-[var(--ava-primary,#3668fc)] text-[color:var(--ava-on-primary,#ffffff)] hover:bg-[var(--ava-primary-strong,#1f45f1)]"
      >
        Iniciar conversa
      </button>
    </form>
  )
}

export default UserDataForm
