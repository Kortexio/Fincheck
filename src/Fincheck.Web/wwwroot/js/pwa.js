(function () {
  "use strict";

  function urlBase64ToUint8Array(base64String) {
    const padding = "=".repeat((4 - (base64String.length % 4)) % 4);
    const base64 = (base64String + padding).replace(/-/g, "+").replace(/_/g, "/");
    const raw = atob(base64);
    const output = new Uint8Array(raw.length);
    for (let i = 0; i < raw.length; i++) output[i] = raw.charCodeAt(i);
    return output;
  }

  async function ensureServiceWorker() {
    if (!("serviceWorker" in navigator)) {
      return { ok: false, reason: "unsupported", message: "Service Worker não é suportado neste browser." };
    }

    // Drop legacy workers that cached authenticated HTML (e.g. /dashboard → login).
    const existing = await navigator.serviceWorker.getRegistrations();
    for (const reg of existing) {
      const script = reg.active?.scriptURL || reg.waiting?.scriptURL || reg.installing?.scriptURL || "";
      if (script.includes("/service-worker.js")) {
        // Keep registration; new install bumps cache via skipWaiting.
      }
    }

    const registration = await navigator.serviceWorker.register("/service-worker.js", { scope: "/" });
    return { ok: true, registration };
  }

  async function clearShellCaches() {
    if (!("caches" in window)) return;
    const keys = await caches.keys();
    await Promise.all(
      keys
        .filter((k) => k.startsWith("fincheck-shell-") && k !== "fincheck-shell-v2")
        .map((k) => caches.delete(k))
    );
  }

  window.fincheckPwa = {
    async register() {
      try {
        await clearShellCaches();
        const result = await ensureServiceWorker();
        return result.ok
          ? { ok: true, message: "Service worker registado." }
          : result;
      } catch (err) {
        return { ok: false, reason: "register-failed", message: String(err && err.message ? err.message : err) };
      }
    },

    async subscribe(vapidPublicKey) {
      try {
        const sw = await ensureServiceWorker();
        if (!sw.ok) return sw;

        if (!vapidPublicKey || !String(vapidPublicKey).trim()) {
          return {
            ok: false,
            reason: "no-vapid",
            message: "Chave VAPID não configurada. Service worker ativo; push adiado."
          };
        }

        if (!("PushManager" in window) || !sw.registration.pushManager) {
          return { ok: false, reason: "no-push", message: "Push API não disponível neste browser." };
        }

        const permission = await Notification.requestPermission();
        if (permission !== "granted") {
          return { ok: false, reason: "denied", message: "Permissão de notificações negada." };
        }

        let subscription = await sw.registration.pushManager.getSubscription();
        if (!subscription) {
          subscription = await sw.registration.pushManager.subscribe({
            userVisibleOnly: true,
            applicationServerKey: urlBase64ToUint8Array(String(vapidPublicKey).trim())
          });
        }

        const json = subscription.toJSON();
        return {
          ok: true,
          endpoint: json.endpoint,
          p256dh: json.keys && json.keys.p256dh,
          auth: json.keys && json.keys.auth
        };
      } catch (err) {
        return { ok: false, reason: "subscribe-failed", message: String(err && err.message ? err.message : err) };
      }
    },

    async unsubscribe() {
      try {
        if (!("serviceWorker" in navigator)) {
          return { ok: false, reason: "unsupported", message: "Service Worker não suportado." };
        }
        const registration = await navigator.serviceWorker.ready;
        const subscription = await registration.pushManager.getSubscription();
        if (!subscription) {
          return { ok: true, endpoint: null, message: "Sem subscrição ativa." };
        }
        const endpoint = subscription.endpoint;
        await subscription.unsubscribe();
        return { ok: true, endpoint, message: "Subscrição removida no browser." };
      } catch (err) {
        return { ok: false, reason: "unsubscribe-failed", message: String(err && err.message ? err.message : err) };
      }
    }
  };

  if (document.readyState === "loading") {
    document.addEventListener("DOMContentLoaded", () => {
      window.fincheckPwa.register().catch(() => undefined);
    });
  } else {
    window.fincheckPwa.register().catch(() => undefined);
  }
})();
