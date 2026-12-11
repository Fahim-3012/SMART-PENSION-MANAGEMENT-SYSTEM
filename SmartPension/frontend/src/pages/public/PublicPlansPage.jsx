import { useState } from "react";
import { Link } from "react-router-dom";
import { AnimatePresence, motion } from "motion/react";
import { Bot, Globe, LogIn, ShieldCheck, UserPlus } from "lucide-react";
import PlansCatalog from "../shared/PlansCatalog";
import ChatPanel from "../../components/assistant/ChatPanel";
import { Button } from "../../components/ui";
import { useAuth, homeFor } from "../../context/AuthContext";
import { useI18n } from "../../context/PreferencesContext";

/** Public product catalogue with the guest assistant (registration and claim guidance). */
export default function PublicPlansPage() {
  const { t, lang, update } = useI18n();
  const { user } = useAuth();
  const [chatOpen, setChatOpen] = useState(false);
  return (
    <div style={{ minHeight: "100vh", background: "var(--c-bg)" }}>
      <header className="topbar" style={{ position: "sticky", top: 0, zIndex: 20 }}>
        <Link to="/" className="row" style={{ gap: 10, textDecoration: "none", color: "inherit" }}>
          <span className="sidebar__logo" aria-hidden style={{ width: 36, height: 36 }}><ShieldCheck size={20} /></span>
          <strong>{t("app.fullName")}</strong>
        </Link>
        <div className="topbar__actions">
          <button className="icon-btn lang-btn" onClick={() => update({ lang: lang === "en" ? "bn" : "en" })} aria-label="Switch language / ভাষা পরিবর্তন">
            <Globe size={18} aria-hidden /> {t("top.language")}
          </button>
          {user ? <Button to={homeFor(user)}>{t("nav.dashboard")}</Button> : (
            <>
              <Button variant="outline" to="/login" icon={LogIn}>{t("auth.login")}</Button>
              <Button to="/register" icon={UserPlus}>{t("auth.createAccount")}</Button>
            </>
          )}
        </div>
      </header>
      <main className="content" style={{ maxWidth: 1240, margin: "0 auto" }}>
        <PlansCatalog mode={user?.roles?.includes("Customer") ? "customer" : "public"} />
      </main>
      <AnimatePresence>
        {chatOpen && (
          <motion.div className="assistant-panel" role="dialog" aria-label={t("ai.title")}
            initial={{ opacity: 0, y: 16 }} animate={{ opacity: 1, y: 0 }} exit={{ opacity: 0, y: 16 }} transition={{ duration: 0.2 }}>
            <ChatPanel compact guest={!user} onClose={() => setChatOpen(false)} />
          </motion.div>
        )}
      </AnimatePresence>
      <button className="assistant-fab" onClick={() => setChatOpen((o) => !o)} aria-expanded={chatOpen} aria-label={t("ai.open")}>
        <Bot size={24} aria-hidden />
        <span className="assistant-fab__text">{t("ai.open")}</span>
      </button>
    </div>
  );
}
