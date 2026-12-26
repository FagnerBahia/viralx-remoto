// Viral X Remoto na Cloudflare: liga o painel ao computador atendido.
// As paginas e o app ficam em ./public; aqui so passam as conexoes em tempo real.
import { DurableObject } from 'cloudflare:workers';

export default {
  async fetch(request, env) {
    const url = new URL(request.url);
    if (!['/computador', '/painel', '/convidado'].includes(url.pathname)) return new Response('Nao encontrado', { status: 404 });
    if (request.headers.get('Upgrade') !== 'websocket') return new Response('Esperava WebSocket', { status: 426 });
    // So a pagina servida por este endereco pode abrir o painel.
    if (url.pathname !== '/computador' && request.headers.get('Origin') !== url.origin) return new Response('Proibido', { status: 403 });
    return env.CENTRAL.get(env.CENTRAL.idFromName('central')).fetch(request);
  }
};

const sha256 = async text => new Uint8Array(await crypto.subtle.digest('SHA-256', new TextEncoder().encode(text)));

// O ID nasce do segredo guardado no computador: ninguem consegue tomar o ID de outro.
async function idFrom(secret) {
  const digest = await sha256(secret);
  let n = 0;
  for (let i = 0; i < 6; i++) n = n * 256 + digest[i];
  return String(100000000 + (n % 900000000));
}

async function sameKey(given, key) {
  const [a, b] = await Promise.all([sha256(given), sha256(key)]);
  let diff = 0;
  for (let i = 0; i < a.length; i++) diff |= a[i] ^ b[i];
  return diff === 0;
}

function send(ws, data) {
  try { ws.send(data); } catch { /* a conexao acabou de cair */ }
}

export class Central extends DurableObject {
  constructor(ctx, env) {
    super(ctx, env);
    // Responde o sinal de vida sem acordar o objeto (nao gera custo de duracao).
    ctx.setWebSocketAutoResponse(new WebSocketRequestResponsePair('ping', 'pong'));
  }

  async fetch(request) {
    const [client, server] = Object.values(new WebSocketPair());
    const role = new URL(request.url).pathname.slice(1);
    this.ctx.acceptWebSocket(server, [role]);
    server.serializeAttachment({ role, id: null, from: request.headers.get('CF-Connecting-IP') || 'local' });
    return new Response(null, { status: 101, webSocket: client });
  }

  find(role, id) {
    return this.ctx.getWebSockets(role).find(ws => {
      const a = ws.deserializeAttachment();
      return a.id === id && !a.dead;
    });
  }

  drop(ws, code, reason) {
    ws.serializeAttachment({ ...ws.deserializeAttachment(), dead: true });
    try { ws.close(code, reason); } catch { /* ja fechada */ }
  }

  async webSocketMessage(ws, message) {
    const info = ws.deserializeAttachment();
    if (info.dead) return;

    if (info.role === 'computador') {
      if (!info.id) {
        const [type, secret] = String(message).split('\n');
        if (type !== 'registrar' || !secret || secret.length < 32) return this.drop(ws, 1008, 'registro invalido');
        const id = await idFrom(secret);
        const old = this.find('computador', id);
        if (old) this.drop(old, 4000, 'substituido');
        const viewer = this.find('painel', id);
        if (viewer) this.drop(viewer, 4001, 'O computador reconectou. Conecte de novo.');
        ws.serializeAttachment({ ...info, id });
        return send(ws, '@id\n' + id);
      }
      // Mensagens com # sao para o servidor: liberar (ou fechar) a pagina de camera.
      if (typeof message === 'string' && message.startsWith('#camera\n')) {
        const guest = this.find('convidado', info.id);
        if (guest) this.drop(guest, 4000, 'Atendimento encerrado.');
        ws.serializeAttachment({ ...info, camera: message.slice(8, 100) });
        return;
      }
      const viewer = this.find('painel', info.id);
      if (viewer) send(viewer, message);
      return;
    }

    if (info.role === 'convidado') {
      if (typeof message !== 'string') return;
      if (!info.id) {
        const [type, id, token] = message.split('\n');
        const host = type === 'entrar' && this.find('computador', id);
        const allowed = host && host.deserializeAttachment().camera;
        if (!allowed || allowed.length < 32 || !await sameKey(token || '', allowed)) return this.drop(ws, 4003, 'Peça pelo aplicativo para mostrar a câmera.');
        const old = this.find('convidado', id);
        if (old) this.drop(old, 4002, 'Outra janela de câmera foi aberta.');
        ws.serializeAttachment({ ...info, id });
        return send(ws, 'pronto');
      }
      const viewer = this.find('painel', info.id);
      if (viewer && /^(cam|voz)\n/.test(message)) send(viewer, 'r' + message);
      return;
    }

    if (typeof message !== 'string') return;
    if (!info.id) return this.open(ws, info, message);
    // Mensagens com @ sao exclusivas do servidor.
    const host = this.find('computador', info.id);
    if (host && !message.startsWith('@')) send(host, message);
  }

  async open(ws, info, message) {
    const [type, id, key] = message.split('\n');
    if (type !== 'abrir') return this.drop(ws, 1008, 'mensagem invalida');
    const missKey = 'erros:' + info.from;
    const miss = await this.ctx.storage.get(missKey);
    const recent = miss && Date.now() < miss.until ? miss.count : 0;
    if (recent >= 8) return this.drop(ws, 4003, 'Muitas tentativas. Aguarde 5 minutos.');
    const secret = this.env.CHAVE_PAINEL || '';
    if (secret.length < 12) return this.drop(ws, 4003, 'O servidor está sem a chave do painel.');
    if (!await sameKey(key || '', secret)) {
      await this.ctx.storage.put(missKey, { count: recent + 1, until: Date.now() + 5 * 60 * 1000 });
      return this.drop(ws, 4003, 'Chave do painel incorreta.');
    }
    const host = this.find('computador', id);
    if (!host) return this.drop(ws, 4004, 'ID não encontrado. O app está aberto no outro computador?');
    const old = this.find('painel', id);
    if (old) {
      this.drop(old, 4002, 'Outra tela se conectou a este computador.');
      send(host, '@saiu');
    }
    this.closeCamera(id);
    ws.serializeAttachment({ ...info, id });
    send(host, '@entrou');
    send(ws, 'pronto');
  }

  closeCamera(id) {
    const guest = this.find('convidado', id);
    if (guest) this.drop(guest, 4000, 'Atendimento encerrado.');
    const host = this.find('computador', id);
    if (host) host.serializeAttachment({ ...host.deserializeAttachment(), camera: '' });
  }

  webSocketClose(ws) { this.left(ws); }
  webSocketError(ws) { this.left(ws); }

  left(ws) {
    const info = ws.deserializeAttachment();
    if (info.dead || !info.id) return;
    this.drop(ws, 1000, 'fim');
    if (info.role === 'convidado') {
      const viewer = this.find('painel', info.id);
      if (viewer) send(viewer, 'rcam\n');
      return;
    }
    if (info.role === 'painel') {
      this.closeCamera(info.id);
      const host = this.find('computador', info.id);
      if (host) send(host, '@saiu');
    } else {
      this.closeCamera(info.id);
      const viewer = this.find('painel', info.id);
      if (viewer) this.drop(viewer, 4001, 'O computador desconectou.');
    }
  }
}
