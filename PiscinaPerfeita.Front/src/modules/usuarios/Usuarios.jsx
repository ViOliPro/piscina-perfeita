// ============================================================
//  Piscina Perfeita — Módulo: Usuários
// ============================================================
import { useState, useEffect } from "react";
import {
  PageHeader,
  Card,
  Badge,
  Button,
  Modal,
  Toolbar,
  SearchInput,
  FilterSelect,
  DataTable,
  FormGrid,
  FormField,
  LoadingSpinner,
  ErrorMessage,
} from "../../components/ui/index.jsx";
import { inputStyle } from "../../components/ui/styles.js";
import {
  usuarioService,
  localService,
  usuarioLocalService,
} from "../../config/services.js";
import {
  ROLES,
  ROLE_LABELS,
  PERFIS,
  PERFIL_LABELS,
} from "../../config/index.js";
import { useAuth } from "../../context/AuthContext.jsx";
import { PERMISSIONS } from "../../helpers/Permissions.js";
import ProtecaoDeRota from "../../helpers/ProtecaoDeRota.jsx";

// ----------------------------------------------------------
// Formulário
// ----------------------------------------------------------
function UsuarioForm({ initial, onSubmit, onCancel, loading }) {
  const isEdit = !!initial;
  const { user: usuarioLogado } = useAuth();
  const logadoEhSuperAdmin =
    (usuarioLogado?.role ?? usuarioLogado?.Role) === ROLES.ADMIN;
  // Espelha a regra da API: e-mail e senha de outra pessoa, só o SuperAdmin.
  const credenciaisBloqueadas =
    isEdit && !logadoEhSuperAdmin && usuarioLogado?.userId !== initial.id;

  const [form, setForm] = useState(
    initial
      ? {
          nome: initial.nome,
          email: initial.email ?? "",
          perfil: String(initial.perfil),
          senha: "",
        }
      : {
          // "completo" | "convite" — criar conta com senha é só do SuperAdmin.
          modo: logadoEhSuperAdmin ? "completo" : "convite",
          nome: "",
          email: "",
          role: String(ROLES.USER),
          senha: "",
          perfil: String(PERFIS.VISUALIZADOR),
          localId: "",
        },
  );
  const set = (key) => (e) => setForm((f) => ({ ...f, [key]: e.target.value }));
  const ehConvite = !isEdit && form.modo === "convite";

  function handleSubmit(e) {
    e.preventDefault();

    if (ehConvite) {
      // Convite por link: quem convida só decide e-mail/papel/perfil/local —
      // nome e senha ficam por conta de quem aceita o convite
      // (ver CompletarConvite.jsx).
      onSubmit({
        email: form.email,
        role: parseInt(form.role),
        perfil: parseInt(form.perfil),
        localId: form.localId || undefined,
        __convite: true,
      });
      return;
    }

    const dto = {
      nome: form.nome,
      email: form.email,
      role: parseInt(form.role),
    };
    if (form.senha) dto.senhaHash = form.senha; // backend deve fazer o hash
    // Perfil e LocalId só existem no fluxo de criação (UsuarioRequestDto);
    // a edição usa UsuarioRequestUpdateDto, que não os possui.
    if (!isEdit) {
      dto.perfil = parseInt(form.perfil);
      if (form.localId) dto.localId = form.localId;
    }
    onSubmit(dto);
  }

  return (
    <form onSubmit={handleSubmit}>
      <FormGrid>
        {!isEdit && !logadoEhSuperAdmin && (
          <p
            style={{
              gridColumn: "1 / -1",
              margin: 0,
              fontSize: 13,
              color: "#5a6b7a",
            }}
          >
            Enviaremos um convite por e-mail. A pessoa define o próprio nome e
            a senha pelo link.
          </p>
        )}
        {!isEdit && logadoEhSuperAdmin && (
          <FormField label="Como cadastrar *" fullWidth>
            <select
              style={inputStyle}
              value={form.modo}
              onChange={set("modo")}
            >
              <option value="completo">Cadastro completo (defino a senha)</option>
              <option value="convite">
                Convite por link (a pessoa define nome e senha)
              </option>
            </select>
          </FormField>
        )}
        {!ehConvite && (
          <FormField label="Nome completo *" fullWidth>
            <input
              required={!ehConvite}
              type="text"
              placeholder="Nome do usuário"
              style={inputStyle}
              value={form.nome}
              onChange={set("nome")}
            />
          </FormField>
        )}
        <FormField label="E-mail *" fullWidth>
          <input
            required
            type="email"
            placeholder="email@empresa.com.br"
            disabled={credenciaisBloqueadas}
            style={inputStyle}
            value={form.email}
            onChange={set("email")}
          />
          {credenciaisBloqueadas && (
            <span style={{ fontSize: 12, color: "#5a6b7a" }}>
              Só a própria pessoa ou um SuperAdmin pode trocar o e-mail e a
              senha. Para uma nova senha, peça que ela use "Esqueci minha senha" na
              tela de login.
            </span>
          )}
        </FormField>
        {!ehConvite && !credenciaisBloqueadas && (
          <FormField
            label={
              isEdit ? "Nova senha (deixe em branco para manter)" : "Senha *"
            }
          >
            <input
              type="password"
              required={!isEdit}
              minLength={8}
              placeholder={
                isEdit ? "Nova senha (opcional)" : "Mínimo 8 caracteres"
              }
              style={inputStyle}
              value={form.senha}
              onChange={set("senha")}
            />
          </FormField>
        )}
        <FormField label="Papel *">
          <select
            required
            disabled={
              isEdit &&
              !logadoEhSuperAdmin &&
              parseInt(form.role) === ROLES.ADMIN
            }
            style={inputStyle}
            value={form.role}
            onChange={set("role")}
          >
            <option value={String(ROLES.USER)}>
              {ROLE_LABELS[ROLES.USER]}
            </option>
            {/* Mantém a opção visível ao editar um SuperAdmin existente, mesmo
                que quem está editando não seja SuperAdmin — evita rebaixar o
                papel por acidente por ausência da opção no <select>. */}
            {(logadoEhSuperAdmin ||
              (isEdit && parseInt(form.role) === ROLES.ADMIN)) && (
              <option value={String(ROLES.ADMIN)}>
                {ROLE_LABELS[ROLES.ADMIN]}
              </option>
            )}
          </select>
        </FormField>
        {!isEdit && (
          <FormField label="Perfil no local *">
            <select
              required
              style={inputStyle}
              value={form.perfil}
              onChange={set("perfil")}
            >
              {Object.entries(PERFIL_LABELS).map(([valor, label]) => (
                <option key={valor} value={valor}>
                  {label}
                </option>
              ))}
            </select>
          </FormField>
        )}
        {!isEdit && parseInt(form.role) === ROLES.ADMIN && (
          <FormField label="ID do Local (opcional)" fullWidth>
            <input
              type="text"
              placeholder="Deixe em branco para não vincular a um local específico"
              style={inputStyle}
              value={form.localId}
              onChange={set("localId")}
            />
          </FormField>
        )}
      </FormGrid>
      <div
        style={{
          display: "flex",
          justifyContent: "flex-end",
          gap: 8,
          marginTop: 16,
        }}
      >
        <Button
          variant="ghost"
          onClick={onCancel}
          type="button"
          permission={PERMISSIONS.USUARIOS.CREATE}
        >
          Cancelar
        </Button>
        <Button
          variant="primary"
          type="submit"
          disabled={loading}
          permission={PERMISSIONS.USUARIOS.CREATE}
        >
          {loading
            ? "Salvando…"
            : isEdit
              ? "Salvar alterações"
              : "Criar usuário"}
        </Button>
      </div>
    </form>
  );
}

// ----------------------------------------------------------
// Vínculos do usuário com Locais (Perfil por Local)
// ----------------------------------------------------------
function VinculoPendente({ vinculo, locaisDisponiveis, onVincular, saving }) {
  const [localId, setLocalId] = useState("");
  return (
    <div
      style={{
        display: "flex",
        alignItems: "center",
        justifyContent: "space-between",
        gap: 8,
        padding: "8px 12px",
        borderRadius: 8,
        background: "#fff8e6",
      }}
    >
      <div style={{ flex: 1 }}>
        <div style={{ fontSize: 13, fontWeight: 600 }}>Vínculo pendente</div>
        <div style={{ fontSize: 12, color: "#5a6b7a" }}>
          {PERFIL_LABELS[vinculo.perfil] ?? "—"} — ainda sem local definido
        </div>
      </div>
      <select
        style={{ ...inputStyle, width: 160 }}
        value={localId}
        onChange={(e) => setLocalId(e.target.value)}
      >
        <option value="">Selecione o local…</option>
        {locaisDisponiveis.map((l) => (
          <option key={l.id} value={l.id}>
            {l.nome}
          </option>
        ))}
      </select>
      <Button
        variant="primary"
        size="sm"
        disabled={!localId || saving}
        onClick={() => onVincular(vinculo, localId)}
        permission={PERMISSIONS.USUARIOS.VINCULO}
      >
        Vincular
      </Button>
    </div>
  );
}

function VinculosLocaisModal({ usuario, open, onClose }) {
  const { user: usuarioLogado } = useAuth();
  const souSuperAdmin = usuarioLogado?.role === ROLES.ADMIN;
  const [vinculos, setVinculos] = useState([]);
  const [locaisDisponiveis, setLocaisDisponiveis] = useState([]);
  const [loading, setLoading] = useState(true);
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState(null);
  const [novo, setNovo] = useState({
    localId: "",
    perfil: String(PERFIS.VISUALIZADOR),
  });

  useEffect(() => {
    if (!open || !usuario) return;
    async function load() {
      try {
        setLoading(true);
        setError(null);
        const [v, l] = await Promise.all([
          usuarioLocalService.porUsuario(usuario.id),
          localService.listar(),
        ]);
        setVinculos(v ?? []);
        setLocaisDisponiveis(l ?? []);
      } catch (err) {
        setError(err.message);
      } finally {
        setLoading(false);
      }
    }
    load();
  }, [open, usuario]);

  async function handleAdd(e) {
    e.preventDefault();
    if (!novo.localId) return;
    try {
      setSaving(true);
      const criado = await usuarioLocalService.criar({
        usuarioId: usuario.id,
        localId: novo.localId,
        perfil: novo.perfil,
      });
      setVinculos((prev) => [...prev, criado]);
      setNovo({ localId: "", perfil: String(PERFIS.VISUALIZADOR) });
    } catch (err) {
      setError(err.message);
    } finally {
      setSaving(false);
    }
  }

  // Oficializa um vínculo pendente (criado automaticamente sem LocalId,
  // seja na criação do usuário por um SuperAdmin) — define o Local.
  async function handleVincularPendente(vinculo, localId) {
    try {
      setSaving(true);
      setError(null);
      const atualizado = await usuarioLocalService.atualizar(vinculo.id, {
        usuarioId: vinculo.usuarioId,
        localId,
        perfil: vinculo.perfil,
      });
      setVinculos((prev) =>
        prev.map((v) => (v.id === atualizado.id ? atualizado : v)),
      );
    } catch (err) {
      setError(err.message);
    } finally {
      setSaving(false);
    }
  }

  async function handleRemove(id) {
    if (!confirm("Remover o acesso deste usuário a este local?")) return;
    try {
      await usuarioLocalService.excluir(id);
      setVinculos((prev) => prev.filter((v) => v.id !== id));
    } catch (err) {
      setError(err.message);
    }
  }

  const localNome = (localId) =>
    locaisDisponiveis.find((l) => l.id === localId)?.nome ??
    "Local desconhecido";

  const vinculosPendentes = vinculos.filter((v) => !v.localId);
  const vinculosAtivos = vinculos.filter((v) => v.localId);

  return (
    <Modal
      open={open}
      onClose={onClose}
      title={`Locais de ${usuario?.nome ?? ""}`}
    >
      {error && <ErrorMessage message={error} />}
      {loading ? (
        <LoadingSpinner />
      ) : (
        <>
          {vinculos.length === 0 && (
            <p style={{ fontSize: 13, color: "#5a6b7a", marginBottom: 12 }}>
              Este usuário ainda não está vinculado a nenhum local.
            </p>
          )}
          <div
            style={{
              display: "flex",
              flexDirection: "column",
              gap: 8,
              marginBottom: 16,
            }}
          >
            {vinculosPendentes.map((v) => (
              <VinculoPendente
                key={v.id}
                vinculo={v}
                locaisDisponiveis={locaisDisponiveis}
                onVincular={handleVincularPendente}
                saving={saving}
              />
            ))}
            {vinculosAtivos.map((v) => (
              <div
                key={v.id}
                style={{
                  display: "flex",
                  alignItems: "center",
                  justifyContent: "space-between",
                  padding: "8px 12px",
                  borderRadius: 8,
                  background: "#f7f9fb",
                }}
              >
                <div>
                  <div
                    style={{
                      fontSize: 13,
                      fontWeight: 600,
                      display: "flex",
                      alignItems: "center",
                      gap: 6,
                    }}
                  >
                    {v.localNome ?? localNome(v.localId)}
                    {v.ehAdministradorPai && (
                      <Badge variant="purple">Administrador responsável</Badge>
                    )}
                  </div>
                  <div style={{ fontSize: 12, color: "#5a6b7a" }}>
                    {PERFIL_LABELS[v.perfil] ?? "—"}
                  </div>
                </div>
                {(!v.ehAdministradorPai || souSuperAdmin) && (
                  <Button
                    variant="danger"
                    size="sm"
                    onClick={() => handleRemove(v.id)}
                    permission={PERMISSIONS.USUARIOS.DELETE}
                  >
                    Remover
                  </Button>
                )}
              </div>
            ))}
          </div>

          <form onSubmit={handleAdd}>
            <FormGrid>
              <FormField label="Vincular a um novo local">
                <select
                  required
                  style={inputStyle}
                  value={novo.localId}
                  onChange={(e) =>
                    setNovo((f) => ({ ...f, localId: e.target.value }))
                  }
                >
                  <option value="">Selecione…</option>
                  {locaisDisponiveis
                    .filter(
                      (l) => !vinculosAtivos.some((v) => v.localId === l.id),
                    )
                    .map((l) => (
                      <option key={l.id} value={l.id}>
                        {l.nome}
                      </option>
                    ))}
                </select>
              </FormField>
              <FormField label="Perfil">
                <select
                  required
                  style={inputStyle}
                  value={novo.perfil}
                  onChange={(e) =>
                    setNovo((f) => ({ ...f, perfil: e.target.value }))
                  }
                >
                  {Object.entries(PERFIL_LABELS).map(([valor, label]) => (
                    <option key={valor} value={valor}>
                      {label}
                    </option>
                  ))}
                </select>
              </FormField>
            </FormGrid>
            <div
              style={{
                display: "flex",
                justifyContent: "flex-end",
                marginTop: 12,
              }}
            >
              <Button
                variant="primary"
                type="submit"
                disabled={saving || !novo.localId}
                permission={PERMISSIONS.USUARIOS.VINCULO}
              >
                {saving ? "Vinculando…" : "+ Vincular local"}
              </Button>
            </div>
          </form>
        </>
      )}
    </Modal>
  );
}

// ----------------------------------------------------------
// Módulo principal
// ----------------------------------------------------------
export default function Usuarios() {
  const { user: usuarioLogado } = useAuth();
  const logadoEhSuperAdmin =
    (usuarioLogado?.role ?? usuarioLogado?.Role) === ROLES.ADMIN;
  const logadoEhAdministrador =
    (usuarioLogado?.perfil ?? usuarioLogado?.Perfil) === PERFIS.ADMINISTRADOR;
  const [usuarios, setUsuarios] = useState([]);
  const [loading, setLoading] = useState(true);
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState(null);
  const [modal, setModal] = useState({ open: false, editing: null });
  const [vinculosModal, setVinculosModal] = useState({
    open: false,
    usuario: null,
  });
  const [search, setSearch] = useState("");
  const [filtroRole, setFiltroRole] = useState("");

  useEffect(() => {
    async function load() {
      try {
        setLoading(true);
        setUsuarios((await usuarioService.listar()) ?? []);
      } catch (err) {
        setError(err.message);
      } finally {
        setLoading(false);
      }
    }
    load();
  }, []);

  function abrirModal(editing) {
    setError(null);
    setModal({ open: true, editing });
  }

  // Limpa o erro do formulário: sem isso, ele reapareceria na página.
  function fecharModal() {
    setError(null);
    setModal({ open: false, editing: null });
  }

  async function handleSave(dto) {
    try {
      setSaving(true);
      setError(null);
      if (modal.editing) {
        const atualizado = await usuarioService.atualizar(
          modal.editing.id,
          dto,
        );
        setUsuarios((prev) =>
          prev.map((u) => (u.id === atualizado.id ? atualizado : u)),
        );
      } else if (dto.__convite) {
        const { __convite, ...conviteDto } = dto;
        const resultado = await usuarioService.criarConvite(conviteDto);
        setModal({ open: false, editing: null });
        alert(
          `Convite enviado para ${resultado.email}. O link expira em 48 horas.`,
        );
        setSaving(false);
        return;
      } else {
        const novo = await usuarioService.criar(dto);
        setUsuarios((prev) => [novo, ...prev]);
      }
      setModal({ open: false, editing: null });
    } catch (err) {
      setError(err.message);
    } finally {
      setSaving(false);
    }
  }

  // A mesma rota faz coisas diferentes conforme quem chama: o Administrador só
  // tira o acesso ao Local atual; o SuperAdmin desativa a conta em definitivo.
  async function handleDelete(usuario) {
    const mensagem = logadoEhSuperAdmin
      ? `Desativar a conta de ${usuario.nome}?\n\nA pessoa perde o acesso a todos os locais, e o nome, o e-mail e o CPF são apagados do cadastro. Os registros feitos por ela (piscinas, análises, estoque e movimentações) continuam no histórico como "Usuário removido".\n\nEsta ação não pode ser desfeita.`
      : `Remover o acesso de ${usuario.nome} ao local atual?\n\nA conta da pessoa e o acesso dela a outros locais não mudam.\n\nSe este for o único local da pessoa, ela fica sem acesso ao sistema, e só um SuperAdmin pode vinculá-la de novo.`;
    if (!confirm(mensagem)) return;
    try {
      setError(null);
      await usuarioService.excluir(usuario.id);
      setUsuarios((prev) => prev.filter((u) => u.id !== usuario.id));
    } catch (err) {
      setError(err.message);
    }
  }

  const filtered = usuarios.filter((u) => {
    const txt = `${u.nome} ${u.email}`.toLowerCase();
    return (
      txt.includes(search.toLowerCase()) &&
      (filtroRole === "" || u.role === parseInt(filtroRole))
    );
  });

  const buttonDisabled = logadoEhSuperAdmin
    ? false
    : logadoEhAdministrador
      ? false
      : true;

  const columns = [
    { key: "nome", label: "Nome" },
    { key: "email", label: "E-mail", render: (v) => v ?? "—" },
    {
      key: "role",
      label: "Papel",
      render: (v) => (
        <Badge variant={v === ROLES.ADMIN ? "info" : "ok"}>
          {ROLE_LABELS[v] ?? "—"}
        </Badge>
      ),
    },
    {
      // Perfil só é retornado pela API no momento da criação do usuário;
      // após uma edição, o campo pode não vir preenchido.
      key: "perfil",
      label: "Perfil",
      render: (v) => (v != null ? (PERFIL_LABELS[v] ?? "—") : "—"),
    },
    {
      key: "createdAt",
      label: "Cadastro",
      render: (v) => (v ? new Date(v).toLocaleDateString("pt-BR") : "—"),
    },
    {
      key: "_acoes",
      label: "",
      render: (_, r) => (
        <div style={{ display: "flex", gap: 6 }}>
          <Button
            variant="ghost"
            size="sm"
            onClick={() => setVinculosModal({ open: true, usuario: r })}
            permission={PERMISSIONS.USUARIOS.VINCULO}
            disabled={buttonDisabled}
            title={
              !logadoEhSuperAdmin || !logadoEhAdministrador
                ? "Somente SuperAdmin pode gerenciar vínculos de local"
                : undefined
            }
          >
            Locais
          </Button>
          {/* Espelha a API: a conta de um SuperAdmin, só outro SuperAdmin altera. */}
          {(logadoEhSuperAdmin || r.role !== ROLES.ADMIN) && (
            <Button
              variant="ghost"
              size="sm"
              onClick={() => abrirModal(r)}
              permission={PERMISSIONS.USUARIOS.EDIT}
            >
              Editar
            </Button>
          )}
          <Button
            variant="danger"
            size="sm"
            onClick={() => handleDelete(r)}
            permission={PERMISSIONS.USUARIOS.DELETE}
          >
            {logadoEhSuperAdmin ? "Desativar conta" : "Remover do local"}
          </Button>
        </div>
      ),
    },
  ];

  if (loading) return <LoadingSpinner />;

  return (
    <ProtecaoDeRota permissao={PERMISSIONS.USUARIOS.VIEW}>
      <div>
        <PageHeader
          title="Usuários"
          description="Controle de acesso ao sistema"
          action={
            <Button
              variant="primary"
              onClick={() => abrirModal(null)}
              permission={PERMISSIONS.USUARIOS.CREATE}
            >
              + Novo usuário
            </Button>
          }
        />

        {error && !modal.open && <ErrorMessage message={error} />}

        <Toolbar>
          <SearchInput
            value={search}
            onChange={setSearch}
            placeholder="Buscar nome ou e-mail…"
          />
          <FilterSelect
            value={filtroRole}
            onChange={setFiltroRole}
            placeholder="Todos os papéis"
            options={[
              { value: String(ROLES.ADMIN), label: ROLE_LABELS[ROLES.ADMIN] },
              { value: String(ROLES.USER), label: ROLE_LABELS[ROLES.USER] },
            ]}
          />
        </Toolbar>

        <Card noPadding>
          <DataTable
            columns={columns}
            data={filtered}
            emptyMessage="Nenhum usuário encontrado."
          />
        </Card>

        <Modal
          open={modal.open}
          onClose={fecharModal}
          title={modal.editing ? "Editar usuário" : "Novo usuário"}
        >
          {/* Dentro do modal: na página, o erro ficaria atrás dele. */}
          {error && <ErrorMessage message={error} />}
          <UsuarioForm
            initial={modal.editing}
            onSubmit={handleSave}
            onCancel={fecharModal}
            loading={saving}
          />
        </Modal>

        <VinculosLocaisModal
          usuario={vinculosModal.usuario}
          open={vinculosModal.open}
          onClose={() => setVinculosModal({ open: false, usuario: null })}
        />
      </div>
    </ProtecaoDeRota>
  );
}
