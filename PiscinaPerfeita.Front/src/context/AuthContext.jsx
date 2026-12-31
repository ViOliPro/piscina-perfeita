// ============================================================
//  Piscina Perfeita — AuthContext
//  Gerencia estado de autenticação globalmente.
// ============================================================
import {
  createContext,
  useContext,
  useState,
  useEffect,
  useCallback,
} from "react";
import { useQueryClient } from "@tanstack/react-query";
import {
  authService,
  descartarSessao,
  registrarSessaoHandlers,
  setAccessToken,
} from "../config/services.js";
import { can } from "../helpers/Permissions.js";

// Cache otimista para evitar flashing da tela —
// a fonte de verdade é o refresh de token no boot.
const USER_KEY = "pp_user";

// ----------------------------------------------------------
// Helpers de Storage Cache
// ----------------------------------------------------------
function readCachedUser() {
  try {
    const raw = localStorage.getItem(USER_KEY);
    return raw ? JSON.parse(raw) : null;
  } catch {
    return null;
  }
}

function saveUserCache(user) {
  localStorage.setItem(USER_KEY, JSON.stringify(user));
}

function clearUserCache() {
  localStorage.removeItem(USER_KEY);
}

// ----------------------------------------------------------
// Context
// ----------------------------------------------------------
const AuthContext = createContext(null);

export function AuthProvider({ children }) {
  const queryClient = useQueryClient();
  const [token, _setToken] = useState(null); // mantido apenas em memória
  const [user, setUser] = useState(readCachedUser()); // estado otimista
  const [bootstrapping, setBootstrapping] = useState(true);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState(null);

  // Atualiza o módulo de serviços (request(), config/services.js) e o
  // state do React na mesma chamada síncrona — nunca via useEffect(token).
  // Um useEffect só roda depois do commit, e o React agrupa a atualização
  // de token/user/bootstrapping do boot numa única leva: as telas que já
  // dependem de isAuthenticated montam e disparam fetch antes do
  // useEffect ter rodado (efeitos de filhos disparam antes dos do pai),
  // então a primeira leva de chamadas sempre saía com o token antigo —
  // por isso o padrão "401 seguido de 200 no retry" no Network tab.
  const setToken = useCallback((newToken) => {
    setAccessToken(newToken);
    _setToken(newToken);
  }, []);

  // Ponto único de toda saída: logout, sessão expirada e exclusão da conta. As
  // chaves do cache não têm usuário nem Local: sem limpar, quem entrasse em
  // seguida na mesma aba veria os dados da sessão anterior. clear() também
  // cancela as consultas em voo. Devolve o token descartado, para o logout.
  const encerrarSessaoLocal = useCallback(() => {
    const tokenAnterior = descartarSessao();
    clearUserCache();
    _setToken(null);
    setUser(null);
    setError(null);
    queryClient.clear();
    return tokenAnterior;
  }, [queryClient]);

  useEffect(() => {
    registrarSessaoHandlers({
      onSessaoRenovada: (sessao) => {
        setToken(sessao.accessToken);
        setUser(sessao.user);
        saveUserCache(sessao.user);
      },
      onSessaoExpirada: encerrarSessaoLocal,
    });
  }, [encerrarSessaoLocal]);

  // Tentativa inicial de restauração da sessão via Refresh Token
  useEffect(() => {
    authService
      .refresh()
      .then((sessao) => {
        setToken(sessao.accessToken);
        setUser(sessao.user);
        saveUserCache(sessao.user);
      })
      .catch(() => {
        clearUserCache();
        setUser(null);
      })
      .finally(() => setBootstrapping(false));
  }, []);

  const login = useCallback(async ({ email, password }) => {
    setLoading(true);
    setError(null);
    try {
      const res = await authService.login({ email, password });
      const accessToken = res.accessToken ?? res.AccessToken;
      const userPayload = res.user ?? res.User;

      setToken(accessToken);
      setUser(userPayload);
      saveUserCache(userPayload);
      return true;
    } catch (err) {
      setError(err.message ?? "Erro ao fazer login.");
      return false;
    } finally {
      setLoading(false);
    }
  }, []);

  const logout = useCallback(() => {
    authService.logout(encerrarSessaoLocal());
  }, [encerrarSessaoLocal]);

  // Login com Google. Retorna { ok, convitePendente } em vez de só
  // true/false: "convite pendente" não é bem um erro — é um sinal pra
  // LoginPage trocar de tela, por isso não usa o `error` global nesse caso.
  const loginGoogle = useCallback(async (idToken) => {
    setLoading(true);
    setError(null);
    try {
      const res = await authService.loginGoogle(idToken);
      setToken(res.accessToken);
      setUser(res.user);
      saveUserCache(res.user);
      return { ok: true };
    } catch (err) {
      if (err.codigo === "ConvitePendente") {
        return { ok: false, convitePendente: true };
      }
      setError(err.message ?? "Erro ao fazer login com Google.");
      return { ok: false };
    } finally {
      setLoading(false);
    }
  }, []);

  // Completa o cadastro do convite ativo via Google.
  const completarConviteGoogle = useCallback(
    async (idToken, aceiteTermos) => {
      setLoading(true);
      setError(null);
      try {
        const res = await authService.completarConviteGoogle(
          idToken,
          aceiteTermos,
        );
        setToken(res.accessToken);
        setUser(res.user);
        saveUserCache(res.user);
        return true;
      } catch (err) {
        setError(
          err.message ?? "Não foi possível concluir seu cadastro agora.",
        );
        return false;
      } finally {
        setLoading(false);
      }
    },
    [],
  );

  // Troca o Local (condomínio/unidade) ativo — usada quando o usuário tem
  // vínculo com mais de um Local. Emite um novo token JWT (com o novo
  // local_id) e atualiza a sessão.
  const switchLocal = useCallback(async (newLocalId) => {
    setLoading(true);
    setError(null);
    try {
      const res = await authService.switchLocal(newLocalId);
      setToken(res.accessToken);
      setUser(res.user);
      saveUserCache(res.user);
      return true;
    } catch (err) {
      setError(err.message ?? "Erro ao trocar de local.");
      return false;
    } finally {
      setLoading(false);
    }
  }, []);

  const isAuthenticated = !!token;

  // Gate de aceite pós-login (ver user.precisaAceitarTermos, calculado pelo
  // backend). Só atualiza o cache local depois que o backend confirmar —
  // não otimista, já que isso é a prova de consentimento.
  const aceitarTermos = useCallback(async () => {
    await authService.aceitarTermos();
    setUser((prev) => {
      const atualizado = { ...prev, precisaAceitarTermos: false };
      saveUserCache(atualizado);
      return atualizado;
    });
  }, []);

  return (
    <AuthContext.Provider
      value={{
        token,
        user,
        isAuthenticated,
        bootstrapping,
        loading,
        error,
        login,
        loginGoogle,
        completarConviteGoogle,
        logout,
        encerrarSessaoLocal,
        switchLocal,
        aceitarTermos,
        setError,
      }}
    >
      {children}
    </AuthContext.Provider>
  );
}

// Custom Hooks
export function useAuth() {
  const ctx = useContext(AuthContext);
  if (!ctx) throw new Error("useAuth deve ser usado dentro de <AuthProvider>");
  return ctx;
}

export function useCan(requiredPermission) {
  const { user } = useAuth();
  return can(requiredPermission, user);
}
