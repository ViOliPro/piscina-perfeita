import { useState } from "react";
import { useAuth } from "../../context/AuthContext.jsx";
import AceiteTermosCheckbox from "./AceiteTermosCheckbox.jsx";
import {
  tokens,
  cardStyle,
  primaryButtonStyle,
  errorTextStyle,
} from "../styles/tokens";

// Tela específica do login com Google quando há convite ativo pro e-mail,
// mas o cadastro ainda não foi concluído. Diferente de CompletarConvite.jsx
// (fluxo por link de e-mail com token de convite): aqui não há nome nem
// senha pra preencher — o Google já garante nome/e-mail, e reenviamos o
// mesmo idToken usado no botão "Entrar com Google" pro backend confirmar a
// identidade de novo antes de criar a conta.
export default function CompletarCadastroGoogle({ idToken, onVoltar }) {
  const { completarConviteGoogle, loading, error, setError } = useAuth();
  const [aceiteTermos, setAceiteTermos] = useState(false);
  const [enviado, setEnviado] = useState(false);

  async function handleSubmit(e) {
    e.preventDefault();
    setError(null);
    if (!aceiteTermos) {
      setError("É necessário aceitar os Termos de Uso e a Política de Privacidade.");
      return;
    }
    const ok = await completarConviteGoogle(idToken, aceiteTermos);
    if (ok) setEnviado(true);
    // Sucesso já salva a sessão no AuthContext — o app troca de tela
    // sozinho quando isAuthenticated vira true, não navegamos daqui.
  }

  return (
    <div
      style={{
        display: "flex",
        justifyContent: "center",
        padding: tokens.spacing(6),
      }}
    >
      <div style={cardStyle}>
        <h2
          style={{
            margin: "0 0 6px",
            fontSize: "19px",
            color: tokens.color.text,
          }}
        >
          Quase lá
        </h2>
        <p
          style={{
            margin: "0 0 16px",
            fontSize: "13px",
            color: tokens.color.textMuted,
          }}
        >
          Encontramos um convite pendente para o seu e-mail do Google. Confirme
          abaixo para concluir seu cadastro.
        </p>

        {enviado ? (
          <p style={{ fontSize: "14px", color: tokens.color.success }}>
            Cadastro concluído! Entrando...
          </p>
        ) : (
          <form onSubmit={handleSubmit}>
            <AceiteTermosCheckbox
              checked={aceiteTermos}
              onChange={setAceiteTermos}
              disabled={loading}
            />

            {error && <p style={errorTextStyle}>{error}</p>}

            <button
              type="submit"
              disabled={loading || !aceiteTermos}
              style={primaryButtonStyle(loading || !aceiteTermos)}
            >
              {loading ? "Confirmando..." : "Concluir cadastro"}
            </button>
          </form>
        )}

        {onVoltar && !enviado && (
          <button
            type="button"
            onClick={onVoltar}
            style={{
              background: "none",
              border: "none",
              cursor: "pointer",
              fontSize: 13,
              color: tokens.color.accent,
              fontFamily: "inherit",
              display: "block",
              margin: "16px auto 0",
            }}
          >
            ← Voltar
          </button>
        )}
      </div>
    </div>
  );
}
