import { useEffect, useState } from "react";
import {
  buscarMeuPerfil,
  atualizarMeuPerfil,
} from "../services/usuarioServiceAdditions";
import {
  tokens,
  cardStyle,
  labelStyle,
  inputStyle,
  primaryButtonStyle,
  errorTextStyle,
  successBannerStyle,
} from "../styles/tokens";
import AlterarSenhaForm from "./AlterarSenhaForm";
import ExcluirMinhaConta from "./ExcluirMinhaConta";

/**
 * Tela "Meu Cadastro". Dados de Perfil e Local são somente leitura aqui —
 * mudar Perfil ou vínculo de Local é responsabilidade do Administrador via
 * tela de gestão de usuários, não do próprio usuário.
 */
export default function MeuPerfil() {
  const [carregando, setCarregando] = useState(true);
  const [salvando, setSalvando] = useState(false);
  const [erro, setErro] = useState(null);
  const [sucesso, setSucesso] = useState(false);
  const [form, setForm] = useState({ nome: "", email: "" });
  const [perfilSomenteLeitura, setPerfilSomenteLeitura] = useState(null);

  useEffect(() => {
    buscarMeuPerfil()
      .then((usuario) => {
        setForm({ nome: usuario.nome, email: usuario.email });
        setPerfilSomenteLeitura({
          perfil: usuario.perfil,
          local: usuario.localAtualNome,
          possuiSenha: usuario.possuiSenha,
          contaDemonstracao: usuario.contaDemonstracao,
        });
      })
      .catch(() => setErro("Não foi possível carregar seus dados."))
      .finally(() => setCarregando(false));
  }, []);

  // Só ajusta a tela: quem recusa a alteração é a API.
  const somenteLeitura = !!perfilSomenteLeitura?.contaDemonstracao;
  const estiloCampo = somenteLeitura
    ? { ...inputStyle, background: "#f4f8fb", color: tokens.color.textMuted }
    : inputStyle;

  async function handleSubmit(e) {
    e.preventDefault();
    if (somenteLeitura) return;
    setErro(null);
    setSucesso(false);

    if (!form.nome.trim()) {
      setErro("Informe seu nome.");
      return;
    }
    if (!/^\S+@\S+\.\S+$/.test(form.email)) {
      setErro("Informe um e-mail válido.");
      return;
    }

    setSalvando(true);
    try {
      await atualizarMeuPerfil(form);
      setSucesso(true);
    } catch (err) {
      setErro(err?.message ?? "Não foi possível salvar as alterações.");
    } finally {
      setSalvando(false);
    }
  }

  if (carregando) {
    return <div style={{ padding: tokens.spacing(6) }}>Carregando...</div>;
  }

  return (
    <div
      style={{
        display: "flex",
        flexDirection: "column",
        gap: tokens.spacing(6),
        alignItems: "center",
        padding: tokens.spacing(4),
      }}
    >
      <div style={cardStyle}>
        <h2
          style={{
            margin: "0 0 4px",
            fontSize: "19px",
            color: tokens.color.text,
          }}
        >
          Meu cadastro
        </h2>
        <p
          style={{
            margin: "0 0 18px",
            fontSize: "13.5px",
            color: tokens.color.textMuted,
          }}
        >
          {perfilSomenteLeitura?.perfil}
          {perfilSomenteLeitura?.local
            ? ` · ${perfilSomenteLeitura.local}`
            : ""}
        </p>

        {somenteLeitura && (
          <p
            style={{
              margin: "0 0 18px",
              fontSize: "13.5px",
              lineHeight: 1.5,
              color: tokens.color.text,
            }}
          >
            Esta é a conta de demonstração. O perfil é somente leitura e não
            pode ser alterado nem excluído.
          </p>
        )}

        {sucesso && (
          <div style={successBannerStyle}>Dados atualizados com sucesso.</div>
        )}

        <form onSubmit={handleSubmit}>
          <div style={{ marginBottom: tokens.spacing(4) }}>
            <label style={labelStyle} htmlFor="nome">
              Nome
            </label>
            <input
              id="nome"
              style={estiloCampo}
              readOnly={somenteLeitura}
              value={form.nome}
              onChange={(e) => setForm((f) => ({ ...f, nome: e.target.value }))}
              autoComplete="name"
            />
          </div>

          <div style={{ marginBottom: tokens.spacing(4) }}>
            <label style={labelStyle} htmlFor="email">
              E-mail
            </label>
            <input
              id="email"
              type="email"
              style={estiloCampo}
              readOnly={somenteLeitura}
              value={form.email}
              onChange={(e) =>
                setForm((f) => ({ ...f, email: e.target.value }))
              }
              autoComplete="email"
            />
          </div>

          {erro && <p style={errorTextStyle}>{erro}</p>}

          {!somenteLeitura && (
            <button
              type="submit"
              disabled={salvando}
              style={{
                ...primaryButtonStyle(salvando),
                marginTop: tokens.spacing(2),
              }}
            >
              {salvando ? "Salvando..." : "Salvar alterações"}
            </button>
          )}
        </form>
      </div>

      {!somenteLeitura && (
        <div style={cardStyle}>
          <h3
            style={{
              margin: "0 0 14px",
              fontSize: "16px",
              color: tokens.color.text,
            }}
          >
            Alterar senha
          </h3>
          <AlterarSenhaForm />
        </div>
      )}

      {/* Sem os dados do perfil não dá para saber qual confirmação pedir. */}
      {perfilSomenteLeitura && !somenteLeitura && (
        <ExcluirMinhaConta possuiSenha={perfilSomenteLeitura.possuiSenha} />
      )}
    </div>
  );
}
