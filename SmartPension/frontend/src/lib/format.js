import {
  Building2, Car, HeartHandshake, HeartPulse, Home, Plane, Shield, ShieldCheck, Umbrella, Briefcase, Bike, Ship, Flame,
} from "lucide-react";

/** Picks the Bangla variant of a field (e.g. titleBn) when available. */
export function localized(obj, field, lang) {
  if (!obj) return "";
  if (lang === "bn") {
    const bn = obj[`${field}Bn`];
    if (bn) return bn;
  }
  return obj[field] ?? "";
}

/** Greeting key based on the current hour. */
export function greetingKey(date = new Date()) {
  const h = date.getHours();
  if (h < 12) return "dash.greetingMorning";
  if (h < 17) return "dash.greetingAfternoon";
  return "dash.greetingEvening";
}

/** yyyy-mm-dd string for <input type="date">. */
export function toInputDate(date) {
  const d = new Date(date);
  const off = d.getTimezoneOffset();
  return new Date(d.getTime() - off * 60000).toISOString().slice(0, 10);
}

/** Splits "one per line" text into a list. */
export const lines = (text) => (text || "").split("\n").map((l) => l.trim()).filter(Boolean);

/** Human file size. */
export function fileSize(bytes) {
  if (!bytes && bytes !== 0) return "";
  if (bytes < 1024) return `${bytes} B`;
  if (bytes < 1024 * 1024) return `${(bytes / 1024).toFixed(0)} KB`;
  return `${(bytes / 1024 / 1024).toFixed(1)} MB`;
}

/** Lucide icon component for an insurance type's icon name. */
const TYPE_ICONS = { HeartHandshake, HeartPulse, Car, Home, Plane, Building2, Shield, ShieldCheck, Umbrella, Briefcase, Bike, Ship, Flame };
export const typeIcon = (name) => TYPE_ICONS[name] || Shield;
export const ICON_CHOICES = Object.keys(TYPE_ICONS);

export const RELATIONSHIPS = ["Spouse", "Son", "Daughter", "Father", "Mother", "Brother", "Sister", "Other"];
export const GENDERS = ["Male", "Female", "Other"];
export const PENSION_TYPES = ["Government", "Autonomous", "Private", "Military", "OldAge"];
export const FREQUENCIES = ["Monthly", "Quarterly", "Yearly"];
export const ONLINE_METHODS = ["BKash", "Nagad", "Rocket", "Card"];
export const PAYMENT_METHODS = ["BKash", "Nagad", "Rocket", "Card", "BankTransfer", "Cash"];
export const COMPLAINT_CATEGORIES = ["General", "Policy", "Premium", "Claim", "Bank", "Verification", "Agent", "Technical"];
export const POLICY_DOC_TYPES = ["Application form", "NID copy", "Medical report", "Vehicle papers", "Property papers", "Passport / visa", "Trade licence", "Other"];
export const CLAIM_DOC_TYPES = ["Hospital bill", "Medical report", "Police report", "Death certificate", "Repair estimate", "Photos", "Receipt", "Other"];

/** Opens an authenticated blob URL (PDF or image) in a new tab. */
export async function openBlob(getUrl) {
  const w = window.open("", "_blank");
  try {
    const url = await getUrl();
    if (w) w.location.href = url; else window.location.href = url;
    setTimeout(() => URL.revokeObjectURL(url), 60_000);
  } catch (e) {
    w?.close();
    throw e;
  }
}
