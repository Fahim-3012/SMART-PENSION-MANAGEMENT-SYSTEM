import { createContext, useCallback, useContext, useEffect, useMemo, useState } from "react";
import { setUnauthorizedHandler, tokenStore } from "../api/client";
import { authApi } from "../api/services";

const AuthContext = createContext(null);

export function AuthProvider({ children }) {
  const [user, setUser] = useState(null);
  const [initializing, setInitializing] = useState(true);

  const logout = useCallback(() => {
    tokenStore.clear();
    setUser(null);
  }, []);

  useEffect(() => {
    setUnauthorizedHandler(() => logout());
    let active = true;
    (async () => {
      if (!tokenStore.get()) {
        setInitializing(false);
        return;
      }
      try {
        const me = await authApi.me();
        if (active) setUser(me);
      } catch {
        tokenStore.clear();
      } finally {
        if (active) setInitializing(false);
      }
    })();
    return () => { active = false; };
  }, [logout]);

  const applyAuth = useCallback((res) => {
    tokenStore.set(res.token);
    setUser(res.user);
    return res.user;
  }, []);

  const login = useCallback(async (email, password, portal) => applyAuth(await authApi.login({ email, password, portal })), [applyAuth]);
  /** Pensioner sign-in, step 2 (the OTP). The first sign-in opens the customer account from the registry. */
  const pensionLogin = useCallback(async (requestId, code) => applyAuth(await authApi.pensionVerify({ requestId, code })), [applyAuth]);
  /** Returns the user when signed in at once, or { pendingVerification, message } when email verification is required. */
  const register = useCallback(async (payload) => {
    const res = await authApi.register(payload);
    if (res.token) return applyAuth(res);
    return { pendingVerification: true, message: res.message };
  }, [applyAuth]);
  const refresh = useCallback(async () => {
    const me = await authApi.me();
    setUser(me);
    return me;
  }, []);

  const value = useMemo(() => {
    const roles = user?.roles || [];
    return {
      user,
      initializing,
      isAuthenticated: !!user,
      isAdmin: roles.includes("Admin") || roles.includes("SuperAdmin"),
      isSuperAdmin: roles.includes("SuperAdmin"),
      isCustomer: roles.includes("Customer"),
      isAgent: roles.includes("Agent"),
      isOfficer: roles.includes("ClaimOfficer"),
      login,
      pensionLogin,
      register,
      logout,
      refresh,
    };
  }, [user, initializing, login, pensionLogin, register, logout, refresh]);

  return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>;
}

export function useAuth() {
  const ctx = useContext(AuthContext);
  if (!ctx) throw new Error("useAuth must be used inside AuthProvider");
  return ctx;
}

/** Portal base path for a signed-in user. */
export function portalFor(user) {
  const roles = user?.roles || [];
  if (roles.includes("Admin") || roles.includes("SuperAdmin")) return "/admin";
  if (roles.includes("ClaimOfficer")) return "/officer";
  if (roles.includes("Agent")) return "/agent";
  return "/app";
}

/** Default landing route for a signed-in user. */
export function homeFor(user) {
  return `${portalFor(user)}/dashboard`;
}
