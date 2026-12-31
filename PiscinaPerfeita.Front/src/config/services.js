// ============================================================
//  Piscina Perfeita — Camada de serviço
//  Todas as respostas da API passam pelo mapper antes de
//  chegar aos módulos. Todos os envios passam pelo toApi*.
// ============================================================
import { API_ENDPOINTS } from "./index.js";
import {
  fromApiAuth,
  toApiLogin,
  fromApiUsuario,
  fromApiUsuarioList,
  toApiUsuario,
  fromApiPiscina,
  fromApiPiscinaList,
  fromApiPiscinaDashboard,
  toApiPiscina,
  fromApiProduto,
  fromApiProdutoList,
  toApiProduto,
  fromApiDeposito,
  fromApiDepositoList,
  toApiDeposito,
  fromApiAnalise,
  fromApiAnaliseList,
  fromApiQualidadeAgua,
  toApiAnalise,
  fromApiEstoque,
  fromApiEstoqueList,
  toApiEstoque,
  fromApiMovimentacao,
  fromApiMovimentacaoList,
  toApiMovimentacao,
  fromApiAplicacaoProduto,
  fromApiAplicacaoProdutoList,
  fromApiUsoProdutos,
  toApiAplicacaoProduto,
  fromApiLocal,
  fromApiLocalList,
  toApiLocal,
  fromApiUsuarioLocal,
  fromApiUsuarioLocalList,
  toApiUsuarioLocal,
  fromApiDashboardHidrometro,
  fromApiHidrometro,
  fromApiHidrometroList,
  toApiHidrometro,
  toApiGoogleLogin,
  toApiCompletarConviteGoogle,
} from "./mappers.js";

// ----------------------------------------------------------
// Helper base
// ----------------------------------------------------------
let refreshPromise = null;

// Muda a cada saída e a cada login. Uma resposta que começou em outra geração é
// da sessão anterior e não pode ser usada.
let geracaoSessao = 0;

// Revogação em andamento do logout; o próximo login espera por ela.
let saidaPendente = Promise.resolve();
let onSessaoRenovada = null;
let onSessaoExpirada = null;

// Token de acesso mantido só em memória (nunca em localStorage — decisão
// de segurança contra roubo via XSS, ver AuthContext.jsx). request()
// precisa lê-lo daqui; até 2026-08-13 ele vinha de localStorage("pp_token"),
// mas essa chave nunca é mais escrita desde a migração pra refresh via
// cookie — por isso nenhuma chamada autenticada levava o header
// Authorization, e tudo voltava 401 exceto login/refresh (que não passam
// por request()). setAccessToken é chamado pelo AuthContext sempre que o
// token muda (login, refresh, switchLocal, logout).
let currentAccessToken = null;

export function setAccessToken(token) {
  currentAccessToken = token;
}

// Descarta a sessão neste módulo e devolve o token que valia até aqui, que o
// logout ainda precisa para revogar a sessão no servidor.
export function descartarSessao() {
  const token = currentAccessToken;
  geracaoSessao++;
  currentAccessToken = null;
  return token;
}

function conferirGeracao(geracao) {
  if (geracao !== geracaoSessao) throw new Error("Sessão encerrada.");
}

export function registrarSessaoHandlers(handlers) {
  onSessaoRenovada = handlers.onSessaoRenovada;
  onSessaoExpirada = handlers.onSessaoExpirada;

  // Retorna uma função para desinscrever/limpar os handlers
  return () => {
    onSessaoRenovada = null;
    onSessaoExpirada = null;
  };
}

// Chama o endpoint de refresh, sem aplicar o resultado à sessão. Chamadas
// simultâneas dividem a mesma requisição, porque o cookie só vale uma vez.
function buscarRefresh() {
  if (!refreshPromise) {
    refreshPromise = fetch(API_ENDPOINTS.refresh, {
      method: "POST",
      credentials: "include",
    })
      .then(async (res) => {
        if (!res.ok) throw new Error("Sessão expirada ou inválida.");
        return fromApiAuth(await res.json());
      })
      .finally(() => {
        // Evita zerar a promessa na mesma micro-task
        queueMicrotask(() => {
          refreshPromise = null;
        });
      });
  }
  return refreshPromise;
}

// Executa e centraliza todas as tentativas de Refresh Token
async function tentarRefresh() {
  const geracao = geracaoSessao;
  let sessao;
  try {
    sessao = await buscarRefresh();
  } catch (err) {
    if (geracao === geracaoSessao) onSessaoExpirada?.();
    throw err;
  }
  // Se a pessoa saiu durante o refresh, a resposta não pode reabrir a sessão.
  conferirGeracao(geracao);
  onSessaoRenovada?.(sessao);
  return sessao;
}

// Revoga a sessão no servidor. Não usa request(): com o token vencido, o refresh
// de lá reabriria a sessão. Aqui o token novo serve só para o próprio logout.
async function revogarSessao(token) {
  const geracao = geracaoSessao;
  const enviar = (accessToken) =>
    fetch(API_ENDPOINTS.logout, {
      method: "POST",
      credentials: "include",
      headers: { Authorization: `Bearer ${accessToken}` },
    });

  // Um refresh em voo troca o cookie: só depois dele dá para revogar o atual.
  let tokenAtual = token;
  if (refreshPromise) {
    tokenAtual = await refreshPromise.then(
      (sessao) => sessao.accessToken,
      () => token,
    );
    if (geracao !== geracaoSessao) return; // já houve outro login
  }

  const res = await enviar(tokenAtual);
  if (res.status !== 401 || geracao !== geracaoSessao) return;

  const sessao = await buscarRefresh();
  if (geracao === geracaoSessao) await enviar(sessao.accessToken);
}

// Antes de um login: um logout atrasado revogaria o cookie da sessão nova. O
// limite de tempo evita travar o login se o servidor não responder.
async function prepararLogin() {
  await Promise.race([
    saidaPendente,
    new Promise((resolve) => setTimeout(resolve, 5000)),
  ]);
  geracaoSessao++;
}

async function request(url, options = {}, _retry = true) {
  const token = currentAccessToken;
  const geracao = geracaoSessao;

  const res = await fetch(url, {
    credentials: "include", // Envia cookies httpOnly do refresh token
    headers: {
      "Content-Type": "application/json",
      ...(token ? { Authorization: `Bearer ${token}` } : {}),
      ...options.headers,
    },
    ...options,
  });

  conferirGeracao(geracao);

  // Tratamento de Token Expirado (401)
  if (res.status === 401 && _retry) {
    try {
      await tentarRefresh();
      return request(url, options, false); // Repete a chamada 1x com novo token
    } catch {
      throw new Error("Sessão expirada. Faça login novamente.");
    }
  }

  if (!res.ok) {
    const erro = await res.json().catch(() => ({ message: res.statusText }));
    const error = new Error(erro.message ?? `Erro ${res.status}`);
    error.status = res.status;
    if (erro.erro) error.codigo = erro.erro;
    throw error;
  }

  if (res.status === 204) return null;

  // Nem todo 200 de sucesso tem corpo (ex.: endpoints que só confirmam uma
  // ação, como POST /account/aceitar-termos, retornam Ok() sem payload).
  // res.json() direto nesses casos estoura "Unexpected end of JSON input"
  // porque o corpo vem vazio — não é exclusividade do 204.
  const texto = await res.text();
  conferirGeracao(geracao);
  return texto ? JSON.parse(texto) : null;
}

function buildUrl(url, params) {
  if (!params || typeof params !== "object") return url;
  const qs = new URLSearchParams();
  for (const [key, value] of Object.entries(params)) {
    if (value === undefined || value === null || value === "") continue;
    qs.set(key, String(value));
  }
  const s = qs.toString();
  if (!s) return url;
  return url.includes("?") ? `${url}&${s}` : `${url}?${s}`;
}

const get = (url, options = {}) => {
  const { params, ...rest } = options;
  return request(buildUrl(url, params), rest);
};
const post = (url, body, opts = {}) =>
  request(
    url,
    { method: "POST", body: JSON.stringify(body) },
    opts.retry ?? true,
  );
const put = (url, body) =>
  request(url, { method: "PUT", body: JSON.stringify(body) });
const del = (url) => request(url, { method: "DELETE" });

// ----------------------------------------------------------
// Auth
// ----------------------------------------------------------
export const authService = {
  login: async (formDto) => {
    await prepararLogin();
    const res = await fetch(API_ENDPOINTS.login, {
      method: "POST",
      credentials: "include",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify(toApiLogin(formDto)),
    });
    if (!res.ok) {
      const err = await res.json().catch(() => ({ message: res.statusText }));
      throw new Error(err.message ?? `Erro ${res.status}`);
    }
    return fromApiAuth(await res.json());
  },

  loginGoogle: async (idToken) => {
    await prepararLogin();
    return post(API_ENDPOINTS.loginGoogle, toApiGoogleLogin({ idToken }), {
      retry: false,
    }).then(fromApiAuth);
  },

  completarConviteGoogle: async (idToken, aceiteTermos) => {
    await prepararLogin();
    return post(
      API_ENDPOINTS.completarConviteGoogle,
      toApiCompletarConviteGoogle({ idToken, aceiteTermos }),
      { retry: false },
    ).then(fromApiAuth);
  },

  forgotPassword: (dto) => post(API_ENDPOINTS.forgotPassword, dto),
  resetPassword: (dto) => post(API_ENDPOINTS.resetPassword, dto),
  completarConvite: (dto) => post(API_ENDPOINTS.completarConvite, dto),

  switchLocal: (newLocalId) =>
    post(`${API_ENDPOINTS.switchLocal}?newLocalId=${newLocalId}`).then(
      fromApiAuth,
    ),

  // Reaproveita o fluxo unificado de tentarRefresh
  refresh: () => tentarRefresh(),

  // Recebe o token devolvido por descartarSessao(). Nunca rejeita: se o servidor
  // não responder, a pessoa já saiu nesta aba.
  logout: (token) => {
    saidaPendente = revogarSessao(token).catch(() => {});
    return saidaPendente;
  },
  aceitarTermos: () => post(API_ENDPOINTS.aceitarTermos, {}),
};

// ----------------------------------------------------------
// Locais (condomínios/unidades)
// ----------------------------------------------------------
export const localService = {
  listar: () => get(API_ENDPOINTS.locais).then(fromApiLocalList),
  buscar: (id) => get(API_ENDPOINTS.localById(id)).then(fromApiLocal),
  criar: (dto) =>
    post(API_ENDPOINTS.locais, toApiLocal(dto)).then(fromApiLocal),
  atualizar: (id, dto) =>
    put(API_ENDPOINTS.localById(id), toApiLocal(dto)).then(fromApiLocal),
  excluir: (id) => del(API_ENDPOINTS.localById(id)),
};

// ----------------------------------------------------------
// Vínculos Usuário ↔ Local
// ----------------------------------------------------------
export const usuarioLocalService = {
  listar: () => get(API_ENDPOINTS.usuariosLocais).then(fromApiUsuarioLocalList),
  buscar: (id) =>
    get(API_ENDPOINTS.usuarioLocalById(id)).then(fromApiUsuarioLocal),
  meusLocais: () => get(API_ENDPOINTS.meusLocais).then(fromApiUsuarioLocalList),
  porUsuario: (usuarioId) =>
    get(API_ENDPOINTS.locaisPorUsuario(usuarioId)).then(
      fromApiUsuarioLocalList,
    ),
  criar: (dto) =>
    post(API_ENDPOINTS.usuariosLocais, toApiUsuarioLocal(dto)).then(
      fromApiUsuarioLocal,
    ),
  atualizar: (id, dto) =>
    put(API_ENDPOINTS.usuarioLocalById(id), toApiUsuarioLocal(dto)).then(
      fromApiUsuarioLocal,
    ),
  excluir: (id) => del(API_ENDPOINTS.usuarioLocalById(id)),
};

// ----------------------------------------------------------
// Usuários
// ----------------------------------------------------------
export const usuarioService = {
  listar: () => get(API_ENDPOINTS.usuarios).then(fromApiUsuarioList),
  buscar: (id) => get(API_ENDPOINTS.usuarioById(id)).then(fromApiUsuario),
  criar: (dto) =>
    post(API_ENDPOINTS.usuarios, toApiUsuario(dto)).then(fromApiUsuario),
  atualizar: (id, dto) =>
    put(API_ENDPOINTS.usuarioById(id), toApiUsuario(dto)).then(fromApiUsuario),
  excluir: (id) => del(API_ENDPOINTS.usuarioById(id)),
  meuPerfil: () => get(API_ENDPOINTS.meuPerfil).then(fromApiUsuario),
  atualizarMeuPerfil: (dto) =>
    put(API_ENDPOINTS.meuPerfil, dto).then(fromApiUsuario),
  alterarSenha: (dto) => put(API_ENDPOINTS.authPasswordSenhaAtualENova, dto),
  excluirMinhaConta: (dto) => post(API_ENDPOINTS.excluirMinhaConta, dto),
  criarConvite: (dto) => post(API_ENDPOINTS.criarConvite, dto),
};

// ----------------------------------------------------------
// Piscinas
// ----------------------------------------------------------
export const piscinaService = {
  /** Listagem leve — só cadastro + responsável (refs / tabela). */
  listar: () => get(API_ENDPOINTS.piscinas).then(fromApiPiscinaList),

  buscar: (id) => get(API_ENDPOINTS.piscinaById(id)).then(fromApiPiscina),

  /**
   * Dashboard analítico sob demanda.
   * Só chamar quando o usuário abrir o dashboard da piscina.
   * params: { inicio?, fim?, limitAnalises?, limitMovimentacoes? }
   */
  dashboard: (id, { inicio, fim, limitAnalises, limitMovimentacoes } = {}) => {
    const params = {};
    if (inicio) params.inicio = inicio;
    if (fim) params.fim = fim;
    if (limitAnalises != null) params.limitAnalises = limitAnalises;
    if (limitMovimentacoes != null)
      params.limitMovimentacoes = limitMovimentacoes;
    return get(API_ENDPOINTS.piscinaDashboard(id), { params }).then(
      fromApiPiscinaDashboard,
    );
  },

  criar: (dto) =>
    post(API_ENDPOINTS.piscinas, toApiPiscina(dto)).then(fromApiPiscina),

  atualizar: (id, dto) =>
    put(API_ENDPOINTS.piscinaById(id), toApiPiscina(dto)).then(fromApiPiscina),

  excluir: (id) => del(API_ENDPOINTS.piscinaById(id)),
};

// ----------------------------------------------------------
// Produtos
// ----------------------------------------------------------
export const produtoService = {
  listar: () => get(API_ENDPOINTS.produtos).then(fromApiProdutoList),
  buscar: (id) => get(API_ENDPOINTS.produtoById(id)).then(fromApiProduto),
  criar: (dto) =>
    post(API_ENDPOINTS.produtos, toApiProduto(dto)).then(fromApiProduto),
  atualizar: (id, dto) =>
    put(API_ENDPOINTS.produtoById(id), toApiProduto(dto)).then(fromApiProduto),
  excluir: (id) => del(API_ENDPOINTS.produtoById(id)),
};

// ----------------------------------------------------------
// Depósitos
// ----------------------------------------------------------
export const depositoService = {
  listar: () => get(API_ENDPOINTS.depositos).then(fromApiDepositoList),
  buscar: (id) => get(API_ENDPOINTS.depositoById(id)).then(fromApiDeposito),
  criar: (dto) =>
    post(API_ENDPOINTS.depositos, toApiDeposito(dto)).then(fromApiDeposito),
  atualizar: (id, dto) =>
    put(API_ENDPOINTS.depositoById(id), toApiDeposito(dto)).then(
      fromApiDeposito,
    ),
  excluir: (id) => del(API_ENDPOINTS.depositoById(id)),
};

// ----------------------------------------------------------
// Análises
// ----------------------------------------------------------
export const analiseService = {
  listar: ({ dataInicio, dataFim, piscinaId, limit } = {}) => {
    const params = {};
    if (dataInicio) params.dataInicio = dataInicio;
    if (dataFim) params.dataFim = dataFim;
    if (piscinaId) params.piscinaId = piscinaId;
    if (limit != null) params.limit = limit;
    return get(API_ENDPOINTS.analises, { params }).then(fromApiAnaliseList);
  },
  buscar: (id) => get(API_ENDPOINTS.analiseById(id)).then(fromApiAnalise),
  criar: (dto) =>
    post(API_ENDPOINTS.analises, toApiAnalise(dto)).then(fromApiAnalise),
  excluir: (id) => del(API_ENDPOINTS.analiseById(id)),
  // inicio/fim opcionais — string ISO ("2026-08-01"). Sem eles, o backend
  // usa os últimos 30 dias por padrão.
  obterQualidadeAgua: (piscinaId, { inicio, fim } = {}) => {
    const params = new URLSearchParams({ piscinaId });
    if (inicio) params.set("inicio", inicio);
    if (fim) params.set("fim", fim);
    return get(`${API_ENDPOINTS.analisesQualidadeAgua}?${params}`).then(
      fromApiQualidadeAgua,
    );
  },
};

// ----------------------------------------------------------
// Estoque
// ----------------------------------------------------------
export const estoqueService = {
  listar: () => get(API_ENDPOINTS.estoques).then(fromApiEstoqueList),
  listarBaixo: () => get(API_ENDPOINTS.estoqueBaixo).then(fromApiEstoqueList),
  listarPorPiscina: (piscinaId) =>
    get(API_ENDPOINTS.estoquesByPiscina(piscinaId)).then(fromApiEstoqueList),
  buscar: (id) => get(API_ENDPOINTS.estoqueById(id)).then(fromApiEstoque),
  criar: (dto) =>
    post(API_ENDPOINTS.estoques, toApiEstoque(dto)).then(fromApiEstoque),
  atualizar: (id, dto) =>
    put(API_ENDPOINTS.estoqueById(id), toApiEstoque(dto)).then(fromApiEstoque),
  excluir: (id) => del(API_ENDPOINTS.estoqueById(id)),
};

// ----------------------------------------------------------
// Hidrômetros
// ----------------------------------------------------------
export const hidrometroService = {
  listar: () => get(API_ENDPOINTS.hidrometros).then(fromApiHidrometroList),
  buscar: (id) => get(API_ENDPOINTS.hidrometroById(id)).then(fromApiHidrometro),
  dashboard: (params = {}) =>
    get(API_ENDPOINTS.hidrometroDashboard, { params }).then(
      fromApiDashboardHidrometro,
    ),
  criar: (dto) =>
    post(API_ENDPOINTS.hidrometros, toApiHidrometro(dto)).then(
      fromApiHidrometro,
    ),
  atualizar: (id, dto) =>
    put(API_ENDPOINTS.hidrometroById(id), toApiHidrometro(dto)).then(
      fromApiHidrometro,
    ),
  excluir: (id) => del(API_ENDPOINTS.hidrometroById(id)),
};

// ----------------------------------------------------------
// Movimentações
// ----------------------------------------------------------
export const movimentacaoService = {
  listar: ({ dataInicio, dataFim, piscinaId, limit } = {}) => {
    const params = {};
    if (dataInicio) params.dataInicio = dataInicio;
    if (dataFim) params.dataFim = dataFim;
    if (piscinaId) params.piscinaId = piscinaId;
    if (limit != null) params.limit = limit;
    return get(API_ENDPOINTS.movimentacoes, { params }).then(
      fromApiMovimentacaoList,
    );
  },

  buscar: (id) =>
    get(API_ENDPOINTS.movimentacaoById(id)).then(fromApiMovimentacao),

  criar: (dto) =>
    post(API_ENDPOINTS.movimentacoes, toApiMovimentacao(dto)).then(
      fromApiMovimentacao,
    ),

  lancarLoteInventario: ({ depositoId, itens, tipoMovimentacao }) =>
    post(API_ENDPOINTS.lancarLoteInventario, {
      DepositoId: depositoId,
      TipoMovimentacao: tipoMovimentacao,
      Itens: itens.map((i) => ({
        ProdutoId: i.produtoId,
        Quantidade: parseFloat(i.quantidade),
        UnidadeLancamento: i.unidadeLancamento || null,
      })),
    }),
};

// ----------------------------------------------------------
// Aplicações de Produto
// ----------------------------------------------------------
export const aplicacaoProdutoService = {
  listar: ({ dataInicio, dataFim, piscinaId, limit } = {}) => {
    const params = {};
    if (dataInicio) params.dataInicio = dataInicio;
    if (dataFim) params.dataFim = dataFim;
    if (piscinaId) params.piscinaId = piscinaId;
    if (limit != null) params.limit = limit;
    return get(API_ENDPOINTS.aplicacoesProduto, { params }).then(
      fromApiAplicacaoProdutoList,
    );
  },
  buscar: (id) =>
    get(API_ENDPOINTS.aplicacaoProdutoById(id)).then(fromApiAplicacaoProduto),
  criar: (dto) =>
    post(API_ENDPOINTS.aplicacoesProduto, toApiAplicacaoProduto(dto)).then(
      fromApiAplicacaoProduto,
    ),
  // inicio/fim opcionais — string ISO. Sem eles, o backend usa os últimos 30 dias.
  obterUsoProdutos: (piscinaId, { inicio, fim } = {}) => {
    const params = { piscinaId };
    if (inicio) params.inicio = inicio;
    if (fim) params.fim = fim;
    return get(API_ENDPOINTS.aplicacoesUsoProdutos, { params }).then(
      fromApiUsoProdutos,
    );
  },
};
