import { useRef, useState } from "react";
import { useQueryClient } from "@tanstack/react-query";
import { useAuth } from "../../context/AuthContext.jsx";
import { ROLES } from "../../config/index.js";
import { Button, Modal } from "../../components/ui/index.jsx";
import { excluirMinhaConta } from "../services/usuarioServiceAdditions";
import {
  tokens,
  cardStyle,
  labelStyle,
  inputStyle,
  errorTextStyle,
  helperTextStyle,
} from "../styles/tokens";

const CONFIRMACAO = "EXCLUIR";

const textoStyle = {
  margin: "0 0 14px",
  fontSize: "13.5px",
  lineHeight: 1.5,
  color: tokens.color.textMuted,
};

const listaStyle = {
  margin: "0 0 14px",
  paddingLeft: 18,
  fontSize: "13.5px",
  lineHeight: 1.5,
  color: tokens.color.text,
};

/**
 * Exclusão da própria conta. possuiSenha só define qual campo mostrar: quem
 * decide a confirmação exigida é o backend.
 */
export default function ExcluirMinhaConta({ possuiSenha }) {
  const { user, encerrarSessaoLocal } = useAuth();
  const queryClient = useQueryClient();
  const [aberto, setAberto] = useState(false);
  const [valor, setValor] = useState("");
  const [erro, setErro] = useState(null);
  const [enviando, setEnviando] = useState(false);
  const enviandoRef = useRef(false); // trava síncrona contra envio duplo

  const pedeSenha = possuiSenha !== false;
  const preenchido = pedeSenha
    ? valor.length > 0
    : valor.trim() === CONFIRMACAO;

  function fechar() {
    if (enviandoRef.current) return;
    setAberto(false);
    setValor("");
    setErro(null);
  }

  async function handleSubmit(e) {
    e.preventDefault();
    if (enviandoRef.current || !preenchido) return;

    enviandoRef.current = true;
    setEnviando(true);
    setErro(null);
    try {
      await excluirMinhaConta(
        pedeSenha ? { senha: valor } : { confirmacao: valor.trim() },
      );
    } catch (err) {
      // O 429 do limite de tentativas vem sem corpo, portanto sem mensagem.
      setErro(
        err?.status === 429
          ? "Muitas tentativas. Aguarde um minuto e tente de novo."
          : err?.message || "Não foi possível excluir sua conta agora.",
      );
      enviandoRef.current = false;
      setEnviando(false);
      return;
    }

    // Sem sessão, o App mostra a tela de login.
    encerrarSessaoLocal();
    queryClient.clear();
  }

  const titulo = (
    <h3
      style={{ margin: "0 0 8px", fontSize: "16px", color: tokens.color.text }}
    >
      Excluir minha conta
    </h3>
  );

  if (user?.role === ROLES.ADMIN) {
    return (
      <div style={cardStyle}>
        {titulo}
        <p style={{ ...textoStyle, margin: 0 }}>
          Um SuperAdmin não pode excluir a própria conta. Peça a outro
          SuperAdmin.
        </p>
      </div>
    );
  }

  return (
    <div style={cardStyle}>
      {titulo}
      <p style={textoStyle}>
        Apaga seus dados pessoais e encerra seu acesso a todos os Locais. Não é
        possível desfazer.
      </p>
      <Button variant="danger" fullWidth onClick={() => setAberto(true)}>
        Excluir minha conta
      </Button>

      <Modal open={aberto} onClose={fechar} title="Excluir minha conta">
        <form onSubmit={handleSubmit}>
          <p style={{ ...textoStyle, color: tokens.color.error }}>
            <strong>Esta ação não tem volta.</strong> Nem o suporte consegue
            recuperar a conta.
          </p>

          <strong style={{ fontSize: 13 }}>O que é apagado</strong>
          <ul style={listaStyle}>
            <li>Seu nome, e-mail, senha e CPF (se houver) no cadastro.</li>
            <li>Seu acesso a todos os Locais, em todos os aparelhos.</li>
            <li>
              Os convites enviados ao seu e-mail. Os que você enviou e ainda não
              foram usados deixam de valer.
            </li>
          </ul>

          <strong style={{ fontSize: 13 }}>O que é mantido</strong>
          <ul style={listaStyle}>
            <li>
              O histórico dos Locais (piscinas, análises, estoque, aplicações e
              movimentações), que passa a mostrar &quot;Usuário removido&quot;.
            </li>
            <li>
              Os registros de auditoria, que podem conter seu e-mail, endereço
              IP e navegador. Veja a{" "}
              <a
                href="/politica-de-privacidade"
                target="_blank"
                rel="noreferrer"
              >
                Política de Privacidade
              </a>
              .
            </li>
          </ul>

          <div style={{ marginBottom: tokens.spacing(4) }}>
            <label style={labelStyle} htmlFor="confirmarExclusao">
              {pedeSenha
                ? "Digite sua senha atual para confirmar"
                : `Digite ${CONFIRMACAO} para confirmar`}
            </label>
            <input
              id="confirmarExclusao"
              type={pedeSenha ? "password" : "text"}
              style={inputStyle}
              value={valor}
              onChange={(e) => setValor(e.target.value)}
              disabled={enviando}
              autoComplete={pedeSenha ? "current-password" : "off"}
              autoCapitalize={pedeSenha ? "none" : "characters"}
              aria-invalid={!!erro}
              aria-describedby={erro ? "erroExclusao" : undefined}
            />
            {/* Junto do campo: no topo do modal, ficaria fora da tela no
                celular. */}
            {erro && (
              <p id="erroExclusao" role="alert" style={errorTextStyle}>
                {erro}
              </p>
            )}
            {pedeSenha && (
              <p style={{ ...helperTextStyle, margin: "6px 0 0" }}>
                Não lembra a senha? Saia e use &quot;Esqueci minha senha&quot;
                na tela de login.
              </p>
            )}
          </div>

          <div
            style={{
              display: "flex",
              flexWrap: "wrap",
              justifyContent: "flex-end",
              gap: 8,
              marginBottom: tokens.spacing(2),
            }}
          >
            <Button onClick={fechar} disabled={enviando}>
              Cancelar
            </Button>
            <Button
              type="submit"
              variant="danger"
              disabled={enviando || !preenchido}
            >
              {enviando ? "Excluindo..." : "Excluir definitivamente"}
            </Button>
          </div>
        </form>
      </Modal>
    </div>
  );
}
