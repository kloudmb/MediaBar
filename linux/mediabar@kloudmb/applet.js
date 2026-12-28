const { Cinnamon, Clutter, Cogl, Cvc, GdkPixbuf, Gio, GLib, Gtk, Pango, St } = imports.gi;
const Applet = imports.ui.applet;
const PopupMenu = imports.ui.popupMenu;
const Settings = imports.ui.settings;
const Slider = imports.ui.slider;
const Tooltips = imports.ui.tooltips;
const { SPOTIFY, appKey, Limiter } = require('./logica.js');

const BUS = 'org.mpris.MediaPlayer2.spotify';
const PATH = '/org/mpris/MediaPlayer2';
const PLAYER = 'org.mpris.MediaPlayer2.Player';
const DESKTOP_IDS = ['spotify.desktop', 'com.spotify.Client.desktop', 'spotify_spotify.desktop'];
const DIM = 180;
const OFF = 100;
const SETTLE_MS = 150;

/// A roda é tratada por quem contém a trilha, com o passo escolhido pela pessoa.
class VolumeSlider extends Slider.Slider {
    constructor(onPick) {
        super(0, false);
        this.actor.add_style_class_name('mediabar-slider');
        this.actor.y_align = Clutter.ActorAlign.CENTER;
        this.connect('value-changed', () => onPick(this.value));
    }

    _onScrollEvent() { return Clutter.EVENT_PROPAGATE; }

    _startDragging(actor, event) {
        if (event.get_button() !== 1) return Clutter.EVENT_PROPAGATE;
        super._startDragging(actor, event);
        return Clutter.EVENT_STOP;
    }
}

function volumeIcon(volume, muted) {
    return 'audio-volume-' + (muted || volume < 0.01 ? 'muted' : volume < 0.34 ? 'low' : volume < 0.67 ? 'medium' : 'high');
}

/// Passos inteiros da roda. Touchpads mandam frações, acumuladas em holder.wheel.
function wheelSteps(event, holder) {
    if (event.is_pointer_emulated()) return 0; // o mesmo giro também chega como evento original
    switch (event.get_scroll_direction()) {
    case Clutter.ScrollDirection.UP: return 1;
    case Clutter.ScrollDirection.DOWN: return -1;
    case Clutter.ScrollDirection.SMOOTH: {
        holder.wheel = (holder.wheel || 0) - event.get_scroll_delta()[1];
        const steps = Math.trunc(holder.wheel);
        holder.wheel -= steps;
        return steps;
    }
    default: return 0;
    }
}

class MediaBar extends Applet.Applet {
    constructor(metadata, orientation, panelHeight, instanceId) {
        super(orientation, panelHeight, instanceId);
        this.setAllowedLayout(Applet.AllowedLayout.HORIZONTAL);
        this.path = metadata.path;
        this.running = false;
        this.playing = false;
        this.song = '';
        this.artist = '';
        this.artUrl = '';
        this.apps = new Map(); // chave -> { key, name, icon, streams: [{ stream, signals }] }
        this.rows = new Map();
        this.cancel = new Gio.Cancellable();

        this.prefs = {};
        this.settings = new Settings.AppletSettings(this.prefs, metadata.uuid, instanceId);
        for (const key of ['show-cover', 'show-text', 'show-skip', 'show-slider', 'show-percent', 'show-mixer',
            'accent', 'text-width', 'slider-width', 'font-size', 'volume-step', 'hide-closed'])
            this.settings.bind(key, key, () => this._applySettings());
        this.settings.bind('limit-volume', 'limit-volume');
        this.settings.bind('limit-new', 'limit-new', () => this._limitToggled());
        this.limiter = new Limiter(this.settings.getValue('known-apps'));

        this._buildBar();
        this._buildMixer(orientation);
        this._applySettings();
        this._watchSpotify();
        this._watchAudio();
    }

    // ---- Barra ----

    _buildBar() {
        this.cover = new St.Bin();
        this.note = new St.Icon({ icon_name: 'audio-x-generic', icon_type: St.IconType.SYMBOLIC });
        this.title = new St.Label({ style_class: 'mediabar-title' });
        this.subtitle = new St.Label({ opacity: DIM });
        for (const label of [this.title, this.subtitle]) label.clutter_text.ellipsize = Pango.EllipsizeMode.END;
        this.text = new St.BoxLayout({ vertical: true, style_class: 'mediabar-text', y_align: Clutter.ActorAlign.CENTER });
        this.text.add_actor(this.title);
        this.text.add_actor(this.subtitle);
        const box = new St.BoxLayout({ y_align: Clutter.ActorAlign.CENTER });
        box.add_actor(this.cover);
        box.add_actor(this.text);
        this.info = new St.Button({ child: box });
        this.info.connect('clicked', () => this._openSpotify());

        this.prev = this._button('media-skip-backward', 'Anterior', () => this._send('Previous'));
        this.play = this._button('media-playback-start', 'Tocar', () => this.running ? this._send('PlayPause') : this._openSpotify());
        this.next = this._button('media-skip-forward', 'Próxima', () => this._send('Next'));
        this.speaker = this._button('audio-volume-high', 'Silenciar o Spotify', () => this._toggleMute(SPOTIFY));
        this.track = new VolumeSlider(v => this._setVolume(SPOTIFY, v));
        this.track.connect('drag-end', () => this._showVolume());
        this.percent = new St.Label({ style_class: 'mediabar-percent', opacity: DIM, y_align: Clutter.ActorAlign.CENTER });
        this.mixer = this._button(null, 'Volume por aplicativo', () => this.menu.toggle());
        this.mixer.child.gicon = Gio.icon_new_for_string(this.path + '/icons/mixer-symbolic.svg');

        for (const actor of [this.info, this.prev, this.play, this.next, this.speaker, this.track.actor, this.percent, this.mixer])
            this.actor.add_actor(actor);
        this.actor.connect('scroll-event', (a, event) => {
            this._wheel(SPOTIFY, event, this);
            return Clutter.EVENT_STOP;
        });

        for (const [name, act] of [['Abrir o Spotify', () => this._openSpotify()], ['Volume por aplicativo', () => this.menu.open(true)]]) {
            const item = new PopupMenu.PopupMenuItem(name);
            item.connect('activate', act);
            this._applet_context_menu.addMenuItem(item);
        }
    }

    _button(icon, tip, act) {
        const child = new St.Icon({ icon_type: St.IconType.SYMBOLIC, icon_size: 16 });
        if (icon) child.icon_name = icon;
        const button = new St.Button({ child, style_class: 'mediabar-button', accessible_name: tip });
        button.tip = new Tooltips.Tooltip(button, tip);
        button.connect('clicked', act);
        return button;
    }

    _setButton(button, icon, tip) {
        button.child.icon_name = icon;
        button.tip.set_text(tip);
        button.accessible_name = tip;
    }

    _applySettings() {
        const p = this.prefs;
        // Spotify fechado: sobra só o botão do mixer.
        const full = this.running || !p['hide-closed'];
        const height = this.panel ? this.panel.height / global.ui_scale : 40;
        this.coverSize = Math.max(16, Math.min(32, Math.floor(height) - 8));
        this.cover.style = `width: ${this.coverSize}px; height: ${this.coverSize}px;`;
        this.note.icon_size = Math.floor(this.coverSize / 2);
        this.info.visible = full && (p['show-cover'] || p['show-text']);
        this.cover.visible = p['show-cover'];
        this.text.visible = p['show-text'];
        this.subtitle.visible = height >= 34;
        this.prev.visible = this.next.visible = full && p['show-skip'];
        this.play.visible = this.speaker.visible = full;
        this.track.actor.visible = full && p['show-slider'];
        this.percent.visible = full && p['show-percent'];
        this.mixer.visible = p['show-mixer'];
        this.text.style = `width: ${p['text-width']}px;`;
        this.title.style = this.percent.style = `font-size: ${p['font-size']}px;`;
        this.subtitle.style = `font-size: ${p['font-size'] - 1}px;`;
        this.track.actor.style = this._trackStyle(p['slider-width']);
        for (const row of this.rows.values()) row.slider.actor.style = this._trackStyle(120);
        this._loadCover();
        this._showState();
        this._showVolume();
    }

    _setAppletReactivity() {
        super._setAppletReactivity();
        if (this.mixer) this._updateReactive(); // a classe base chama antes de a barra existir
    }

    /// No modo de edição do painel, os controles deixam o clique passar para o arraste do Cinnamon.
    _updateReactive() {
        const on = !global.settings.get_boolean('panel-edit-mode');
        for (const actor of [this.info, this.play, this.speaker, this.track.actor, this.mixer]) actor.reactive = on;
        this.prev.reactive = this.next.reactive = on && !!this.song;
    }

    _trackStyle(width) { return `width: ${width}px; -slider-active-background-color: ${this.prefs.accent};`; }

    on_panel_height_changed() { this._applySettings(); }

    // ---- Spotify (MPRIS) ----

    _watchSpotify() {
        this.propsId = Gio.DBus.session.signal_subscribe(BUS, 'org.freedesktop.DBus.Properties', 'PropertiesChanged', PATH, PLAYER,
            Gio.DBusSignalFlags.NONE, (c, sender, path, iface, signal, params) => this._readProps(params.get_child_value(1)));
        this.watchId = Gio.bus_watch_name(Gio.BusType.SESSION, BUS, Gio.BusNameWatcherFlags.NONE,
            () => {
                this.running = true;
                this._applySettings();
                this._call('org.freedesktop.DBus.Properties', 'GetAll', new GLib.Variant('(s)', [PLAYER]),
                    reply => this._readProps(reply.get_child_value(0)));
            },
            () => {
                this.running = this.playing = false;
                this.song = this.artist = this.artUrl = '';
                this._applySettings();
            });
    }

    _call(iface, method, params, done) {
        Gio.DBus.session.call(BUS, PATH, iface, method, params, null, Gio.DBusCallFlags.NO_AUTO_START, 3000, this.cancel, (c, res) => {
            try {
                const reply = c.call_finish(res);
                if (done) done(reply);
            } catch (e) {
                this._log(method, e); // o Spotify pode fechar a qualquer momento
            }
        });
    }

    _log(what, e) {
        if (!this.cancel.is_cancelled()) global.log(`MediaBar: ${what}: ${e.message}`);
    }

    _send(method) { this._call(PLAYER, method, null); }

    _readProps(dict) {
        const props = dict.deep_unpack();
        if (props.PlaybackStatus) this.playing = props.PlaybackStatus.deep_unpack() === 'Playing';
        if (props.Metadata) {
            const meta = props.Metadata.deep_unpack();
            const get = key => meta[key] ? meta[key].deep_unpack() : '';
            this.song = String(get('xesam:title'));
            this.artist = [].concat(get('xesam:artist')).join(', ');
            this.artUrl = String(get('mpris:artUrl'));
        }
        this._loadCover();
        this._showState();
    }

    _showState() {
        this.title.text = this.song || 'Spotify';
        this.subtitle.text = this.song ? this.artist : this.running ? 'Nada tocando' : 'Clique para abrir';
        this._updateReactive();
        this._setButton(this.play, this.playing ? 'media-playback-pause' : 'media-playback-start', this.playing ? 'Pausar' : 'Tocar');
        for (const button of [this.prev, this.next]) {
            button.opacity = this.song ? 255 : OFF;
        }
    }

    _loadCover() {
        const url = this.prefs['show-cover'] && /^(https|file):\/\//.test(this.artUrl) ? this.artUrl : '';
        const wanted = `${url} ${this.coverSize}`;
        if (wanted === this.coverWanted) return;
        this.coverWanted = wanted;
        this.cover.set_child(this.note);
        if (!url) return;
        Gio.File.new_for_uri(url).read_async(GLib.PRIORITY_DEFAULT, this.cancel, (file, res) => {
            try {
                const stream = file.read_finish(res);
                const px = this.coverSize * global.ui_scale;
                GdkPixbuf.Pixbuf.new_from_stream_at_scale_async(stream, px, px, true, this.cancel, (o, res2) => {
                    try {
                        const pixbuf = GdkPixbuf.Pixbuf.new_from_stream_finish(res2);
                        if (wanted === this.coverWanted) this._showCover(pixbuf); // senão, a música já mudou
                    } catch (e) { this._coverFailed(wanted, e); }
                    stream.close_async(GLib.PRIORITY_DEFAULT, null, null);
                });
            } catch (e) { this._coverFailed(wanted, e); }
        });
    }

    _coverFailed(wanted, e) {
        this._log('capa', e);
        if (wanted === this.coverWanted) this.coverWanted = null; // tenta de novo no próximo aviso do Spotify
    }

    _showCover(pixbuf) {
        const width = pixbuf.get_width(), height = pixbuf.get_height();
        const content = new Clutter.Image();
        content.set_data(pixbuf.get_pixels(), pixbuf.get_has_alpha() ? Cogl.PixelFormat.RGBA_8888 : Cogl.PixelFormat.RGB_888,
            width, height, pixbuf.get_rowstride());
        this.cover.set_child(new Clutter.Actor({ content, width, height }));
    }

    _openSpotify() {
        const system = Cinnamon.AppSystem.get_default();
        for (const id of DESKTOP_IDS) {
            const app = system.lookup_app(id);
            if (app) { app.activate(); return; }
        }
        if (this.running) this._call('org.mpris.MediaPlayer2', 'Raise', null);
    }

    // ---- Áudio ----

    _watchAudio() {
        this.control = new Cvc.MixerControl({ name: 'MediaBar' });
        this.norm = this.control.get_vol_max_norm();
        this.controlSignals = [
            this.control.connect('stream-added', (c, id) => this._streamAdded(c.lookup_stream_id(id))),
            this.control.connect('stream-removed', (c, id) => this._streamRemoved(id))
        ];
        this.control.open();
    }

    _streamAdded(stream) {
        if (!(stream instanceof Cvc.MixerSinkInput) || stream.is_virtual || stream.is_event_stream ||
            stream.application_id === 'org.freedesktop.libcanberra') return;
        const key = appKey(stream.name, stream.application_id);
        if (!key) return;
        if (!this.apps.has(key)) this.apps.set(key, { key, name: stream.name || stream.application_id, icon: stream.icon_name, streams: [] });
        const signals = ['notify::volume', 'notify::is-muted'].map(s => stream.connect(s, () => this._volumeChanged(key)));
        const entry = { id: stream.id, stream, signals };
        // Ao surgir, o som informa 0, depois 100%, e só então o volume que o app pediu.
        entry.timer = GLib.timeout_add(GLib.PRIORITY_DEFAULT, SETTLE_MS, () => {
            entry.timer = 0;
            this._limit(key, stream);
            return GLib.SOURCE_REMOVE;
        });
        this.apps.get(key).streams.push(entry);
        this._appsChanged();
    }

    _limit(key, stream) {
        if (!this.prefs['limit-new']) return;
        const max = this.prefs['limit-volume'] / 100;
        if (this.limiter.check(key, stream.volume / this.norm, max, Date.now())) this._push(stream, max);
        this._saveKnown();
        this._volumeChanged(key);
    }

    _forget({ stream, signals, timer }) {
        signals.forEach(s => stream.disconnect(s));
        if (timer) GLib.source_remove(timer);
    }

    _streamRemoved(id) {
        for (const app of this.apps.values()) {
            const i = app.streams.findIndex(s => s.id === id);
            if (i < 0) continue;
            this._forget(app.streams.splice(i, 1)[0]);
            if (!app.streams.length) this.apps.delete(app.key);
            this._appsChanged();
            return;
        }
    }

    _limitToggled() {
        if (!this.prefs['limit-new']) return;
        this.limiter.baseline(this.apps.keys());
        this._saveKnown();
    }

    _saveKnown() {
        if (this.limiter.known.size !== this.settings.getValue('known-apps').length)
            this.settings.setValue('known-apps', [...this.limiter.known]);
    }

    _push(stream, volume) {
        stream.volume = Math.round(volume * this.norm);
        stream.push_volume();
    }

    _level(key) {
        const app = this.apps.get(key);
        if (!app) return null;
        const { stream } = app.streams[0];
        return { volume: Math.min(1, stream.volume / this.norm), muted: stream.is_muted };
    }

    _setVolume(key, volume) {
        const app = this.apps.get(key);
        if (app) {
            this.limiter.adjust(key);
            for (const { stream } of app.streams) {
                if (stream.is_muted) stream.change_is_muted(false);
                this._push(stream, Math.max(0, Math.min(1, volume)));
            }
        }
        this._volumeChanged(key);
    }

    _toggleMute(key) {
        const level = this._level(key);
        if (level) this.apps.get(key).streams.forEach(s => s.stream.change_is_muted(!level.muted));
    }

    _wheel(key, event, holder) {
        const steps = wheelSteps(event, holder), level = this._level(key);
        if (steps && level) this._setVolume(key, (level.muted ? 0 : level.volume) + steps * this.prefs['volume-step'] / 100);
    }

    _volumeChanged(key) {
        if (key === SPOTIFY) this._showVolume();
        if (this.rows.has(key)) this._showRow(this.rows.get(key));
    }

    _showVolume() {
        const level = this._level(SPOTIFY);
        const { volume, muted } = level || { volume: 0, muted: false };
        if (!this.track._dragging) this.track.setValue(muted ? 0 : volume);
        this.percent.text = !level ? '–' : muted ? 'mudo' : Math.round(volume * 100) + '%';
        this._setButton(this.speaker, level ? volumeIcon(volume, muted) : 'audio-volume-high',
            !level ? 'O volume aparece quando o Spotify tocar algo' : muted ? 'Reativar o som' : 'Silenciar o Spotify');
        this.speaker.opacity = this.track.actor.opacity = level ? 255 : OFF;
    }

    // ---- Mixer ----

    _buildMixer(orientation) {
        this.menu = new Applet.AppletPopupMenu(this, orientation);
        this._menuManager.addMenu(this.menu);
        const box = new St.BoxLayout({ vertical: true, style_class: 'mediabar-mixer' });
        this.empty = new St.Label({ text: 'Nenhum aplicativo com som aberto.', opacity: DIM });
        this.list = new St.BoxLayout({ vertical: true });
        box.add_actor(new St.Label({ text: 'Volume por aplicativo', style_class: 'mediabar-title' }));
        box.add_actor(this.empty);
        box.add_actor(this.list);
        this.menu.addActor(box);
    }

    _appsChanged() {
        this._showVolume();
        for (const [key, row] of this.rows) {
            // Destruir uma trilha sendo arrastada prenderia o mouse; ela sai ao soltar.
            if (this.apps.has(key) || row.slider._dragging) continue;
            row.actor.destroy();
            this.rows.delete(key);
        }
        for (const app of this.apps.values()) {
            if (!this.rows.has(app.key)) this.rows.set(app.key, this._createRow(app));
            this._showRow(this.rows.get(app.key));
        }
        this.empty.visible = this.rows.size === 0;
    }

    _createRow({ key, name, icon }) {
        const actor = new St.BoxLayout({ style_class: 'mediabar-row', reactive: true });
        const label = new St.Label({ text: name });
        label.clutter_text.ellipsize = Pango.EllipsizeMode.END;
        const note = new St.Label({ text: 'novo, reduzido', opacity: DIM, style: 'font-size: 11px;' });
        const names = new St.BoxLayout({ vertical: true, style_class: 'mediabar-names', y_align: Clutter.ActorAlign.CENTER });
        names.add_actor(label);
        names.add_actor(note);
        const slider = new VolumeSlider(v => this._setVolume(key, v));
        slider.actor.style = this._trackStyle(120);
        slider.actor.can_focus = true;
        slider.actor.accessible_name = 'Volume de ' + name;
        slider.connect('drag-end', () => this._appsChanged());
        const percent = new St.Label({ style_class: 'mediabar-percent', y_align: Clutter.ActorAlign.CENTER });
        const mute = this._button('audio-volume-high', 'Silenciar', () => this._toggleMute(key));
        mute.can_focus = true;
        // Muitos apps não informam ícone; o nome costuma coincidir com o do tema.
        const theme = Gtk.IconTheme.get_default();
        const icon_name = [icon, name.toLowerCase().replace(/ /g, '-')].find(i => i && theme.has_icon(i)) || 'audio-x-generic';
        const image = new St.Icon({ icon_name, icon_size: 20, icon_type: St.IconType.FULLCOLOR, y_align: Clutter.ActorAlign.CENTER });
        for (const child of [image, names, slider.actor, percent, mute]) actor.add_actor(child);
        actor.connect('scroll-event', (a, event) => {
            this._wheel(key, event, actor);
            return Clutter.EVENT_STOP;
        });
        this.list.add_actor(actor);
        return { key, actor, note, slider, percent, mute };
    }

    _showRow(row) {
        const level = this._level(row.key);
        if (!level) return;
        row.note.visible = this.limiter.limited.has(row.key);
        if (!row.slider._dragging) row.slider.setValue(level.volume);
        row.slider.actor.opacity = level.muted ? OFF : 255;
        row.percent.text = level.muted ? 'mudo' : Math.round(level.volume * 100) + '%';
        this._setButton(row.mute, volumeIcon(level.volume, level.muted), level.muted ? 'Reativar o som' : 'Silenciar');
    }

    on_orientation_changed(orientation) { this.menu.setOrientation(orientation); }

    /// O applet roda dentro do Cinnamon: nada pode sobrar depois que ele sai.
    on_applet_removed_from_panel() {
        this.cancel.cancel();
        Gio.bus_unwatch_name(this.watchId);
        Gio.DBus.session.signal_unsubscribe(this.propsId);
        this.controlSignals.forEach(s => this.control.disconnect(s));
        for (const app of this.apps.values()) app.streams.forEach(s => this._forget(s));
        this.apps.clear();
        this.control.close();
        this.settings.finalize();
        this.menu.destroy();
        this.actor.destroy_all_children(); // leva junto as dicas dos botões
    }
}

function main(metadata, orientation, panelHeight, instanceId) {
    return new MediaBar(metadata, orientation, panelHeight, instanceId);
}
