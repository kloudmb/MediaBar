// Regras sem interface, testadas em linux/testes.js.

const SPOTIFY = 'spotify';

/// Identifica o app pelo nome que ele dá ao servidor de som.
/// Ignora números de versão: uma atualização não vira "app novo".
function appKey(name, appId) {
    if (/spotify/i.test(appId || '') || /^spotify$/i.test(name || '')) return SPOTIFY;
    return (name || appId || '').toLowerCase().replace(/\d+(\.\d+)+/g, '#');
}

/// Decide quais sons de apps novos devem ser baixados. Uma vez por app, como no Windows.
class Limiter {
    constructor(known) {
        this.known = new Set(known);
        this.firstSeen = new Map();
        this.adjusted = new Set();
        this.limited = new Set();
    }

    /// Ao ligar a opção, quem já está tocando passa a ser conhecido.
    baseline(keys) { for (const k of keys) this.known.add(k); }

    /// Ajustado pela pessoa: o limite não mexe mais neste app.
    adjust(key) { this.adjusted.add(key); this.limited.delete(key); }

    /// volume e max de 0 a 1, now em ms. true = baixar para max.
    check(key, volume, max, now) {
        if (key === SPOTIFY || key === '') return false;
        const brandNew = !this.known.has(key);
        if (brandNew) { this.known.add(key); this.firstSeen.set(key, now); }
        if (!this.firstSeen.has(key) || this.adjusted.has(key) || now - this.firstSeen.get(key) > 60000) return false;
        // Jogos costumam abrir mais de um som ao iniciar. Os seguintes só são
        // reduzidos se vierem a 100%; outro valor já é escolha de alguém.
        if (volume <= max + 0.005 || !(brandNew || volume > 0.995)) return false;
        this.limited.add(key);
        return true;
    }
}

module.exports = { SPOTIFY, appKey, Limiter };
