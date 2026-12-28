// Uso: cjs linux/testes.js
const { Gio } = imports.gi;
const dir = Gio.File.new_for_commandline_arg(imports.system.programInvocationName).get_parent();
const src = dir.resolve_relative_path('mediabar@kloudmb/logica.js').load_contents(null)[1];
const module = {};
new Function('module', imports.byteArray.toString(src))(module);
const { appKey, Limiter } = module.exports;

let fails = 0;
function eq(want, got, name) {
    const ok = want === got;
    if (!ok) fails++;
    print((ok ? 'ok    ' : 'FALHA ') + name + (ok ? '' : `: esperado ${want}, veio ${got}`));
}

eq('spotify', appKey('Spotify', null), 'spotify pelo nome');
eq('spotify', appKey('qualquer', 'com.spotify.Client'), 'spotify flatpak');
eq('spotify helper', appKey('Spotify Helper', ''), 'nome parecido nao e o spotify');
eq(appKey('Jogo 1.0.2'), appKey('jogo 1.0.10'), 'atualizacao nao vira app novo');
eq('', appKey(null, null), 'som sem nome');

let l = new Limiter(['firefox']);
eq(false, l.check('firefox', 1, 0.3, 0), 'conhecido fica como esta');
eq(false, l.check('spotify', 1, 0.3, 0), 'spotify fica de fora');
eq(false, l.check('', 1, 0.3, 0), 'som sem nome fica de fora');
eq(true, l.check('jogo', 1, 0.3, 0), 'app novo e baixado');
eq(true, l.limited.has('jogo'), 'app novo fica marcado');
eq(true, l.check('jogo', 1, 0.3, 5000), 'segundo som a 100% tambem baixa');
eq(false, l.check('jogo', 0.6, 0.3, 6000), 'outro volume ja e escolha de alguem');
eq(false, l.check('jogo', 1, 0.3, 61000), 'depois de um minuto nao mexe');
eq(false, l.check('baixo', 0.2, 0.3, 0), 'app novo ja baixo fica como esta');
l.check('ajustado', 1, 0.3, 0); l.adjust('ajustado');
eq(false, l.check('ajustado', 1, 0.3, 1000), 'ajuste da pessoa encerra o limite');
eq(false, l.limited.has('ajustado'), 'ajuste da pessoa tira a marca');
l = new Limiter([]); l.baseline(['discord']);
eq(false, l.check('discord', 1, 0.3, 0), 'quem ja tocava ao ligar vira conhecido');
eq(false, new Limiter([...l.known]).check('discord', 1, 0.3, 0), 'lista salva e relida');

imports.system.exit(fails ? 1 : 0);
