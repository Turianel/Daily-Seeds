// Steam Web API: identity from a GetAuthTicketForWebApi ticket, and the public profile.

export const TICKET_IDENTITY = "dailyseeds";

export type TicketResult = { ok: true; steamId: string } | { ok: false; error: string };

/** ISteamUserAuth/AuthenticateUserTicket. The client must create the ticket with identity "dailyseeds". */
export async function authenticateTicket(apiKey: string, appId: string, ticketHex: string): Promise<TicketResult> {
  if (!apiKey) return { ok: false, error: "server has no Steam Web API key" };
  if (!/^[0-9a-fA-F]{16,4096}$/.test(ticketHex)) return { ok: false, error: "malformed ticket" };
  const url = new URL("https://api.steampowered.com/ISteamUserAuth/AuthenticateUserTicket/v1/");
  url.searchParams.set("key", apiKey);
  url.searchParams.set("appid", appId);
  url.searchParams.set("ticket", ticketHex);
  url.searchParams.set("identity", TICKET_IDENTITY);
  let res: Response;
  try {
    res = await fetch(url.toString());
  } catch (e) {
    return { ok: false, error: "Steam unreachable" };
  }
  if (res.status === 403) return { ok: false, error: "Steam rejected the Web API key (403)" };
  if (!res.ok) return { ok: false, error: `Steam HTTP ${res.status}` };
  const body = (await res.json().catch(() => null)) as any;
  const params = body?.response?.params;
  if (params?.result === "OK" && typeof params.steamid === "string") return { ok: true, steamId: params.steamid };
  const err = body?.response?.error;
  return { ok: false, error: err ? `Steam error ${err.errorcode}: ${err.errordesc}` : "unexpected Steam response" };
}

export interface Profile {
  persona: string;
  avatar: string;
}

/** ISteamUser/GetPlayerSummaries: persona name and medium avatar (null when unavailable). */
export async function playerSummary(apiKey: string, steamId: string): Promise<Profile | null> {
  if (!apiKey) return null;
  const url = new URL("https://api.steampowered.com/ISteamUser/GetPlayerSummaries/v2/");
  url.searchParams.set("key", apiKey);
  url.searchParams.set("steamids", steamId);
  try {
    const res = await fetch(url.toString());
    if (!res.ok) return null;
    const p = ((await res.json()) as any)?.response?.players?.[0];
    if (!p) return null;
    return { persona: String(p.personaname ?? ""), avatar: String(p.avatarmedium ?? p.avatar ?? "") };
  } catch {
    return null;
  }
}
