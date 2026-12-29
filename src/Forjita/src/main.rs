mod identity;
mod picture;
mod plan;

use gromi_bot::{Bot, BotIdentity};
use gromi_protocol::{
    AgentInfo, AppManifest, BotCommand, BotCommandSet, ChannelKind, ClientMessage, Id, Intent,
    Member, Permission, ServerMessage, media,
};
use plan::{Config, Report};
use sha2::{Digest, Sha256};
use std::{
    collections::HashSet,
    io::{self, BufRead, Write},
    path::Path,
    time::Duration,
};
use tokio::time::{Instant, timeout};
type Result<T> = std::result::Result<T, Box<dyn std::error::Error + Send + Sync>>;

fn manifest() -> AppManifest {
    AppManifest {
        name: "Forjita".into(),
        description: "Analiza marcadores localmente en Forja y solicita Lechear a CheleBot.".into(),
        icon: "".into(),
        version: 1,
        permissions: vec![Permission::SendMessages],
        intents: vec![
            Intent::GuildMessages,
            Intent::MessageContent,
            Intent::Members,
        ],
        commands: vec![],
        activity: None,
        agent: Some(AgentInfo {
            provider: "Forja local".into(),
            model: "Qwen3-VL".into(),
        }),
    }
}

#[derive(Default)]
struct State {
    members: HashSet<String>,
    target: bool,
    channel: bool,
    command: Option<BotCommand>,
}

impl State {
    fn member(&mut self, c: &Config, m: Member) {
        if m.guild_id != c.guild {
            return;
        }
        let key = m.user.pubkey;
        if key == c.chelebot {
            self.target = m.bot;
        }
        self.members.remove(&key);
        if !m.bot && (c.callers.contains(&key) || c.players.iter().any(|p| p.key == key)) {
            self.members.insert(key);
        }
    }

    fn commands(&mut self, c: &Config, set: BotCommandSet) {
        if set.bot_pubkey != c.chelebot {
            return;
        }
        let mut found = set
            .commands
            .into_iter()
            .filter(|x| x.label.eq_ignore_ascii_case("Lechear"));
        self.command = found.next();
        if found.next().is_some() {
            self.command = None;
        }
    }

    fn allowed(&self, c: &Config, author: &str) -> bool {
        self.channel
            && self.target
            && c.callers.iter().any(|k| k == author)
            && self.members.contains(author)
    }
}

fn requested(text: &str) -> bool {
    matches!(
        text.trim().to_lowercase().as_str(),
        "@forjita lecheá" | "@forjita lechea"
    )
}

async fn run(
    mut bot: Bot,
    id: &BotIdentity,
    c: &Config,
    dir: &Path,
    mut vision: impl AsyncFnMut(String) -> Option<Report>,
) -> Result<()> {
    // Bot Ready omits the command catalog. The server still validates the real registration.
    let mut state = State {
        command: Some(c.lechear.schema()),
        ..Default::default()
    };
    let mut pending: Option<(Id, String, String, Instant)> = None;
    let mut last = None;
    loop {
        let Some(event) = bot.next_event().await else {
            return Err("disconnected".into());
        };
        match event {
            ServerMessage::Ready {
                members,
                channels,
                bot_commands,
                ..
            } => {
                bot.register_manifest(id, &manifest()).await?;
                state.channel = channels.iter().any(|ch| {
                    ch.guild_id == c.guild && ch.id == c.channel && ch.kind == ChannelKind::Text
                });
                for m in members {
                    state.member(c, m);
                }
                for set in bot_commands {
                    state.commands(c, set);
                }
                if !state.channel {
                    return Err("channel".into());
                }
                if !state.target {
                    println!("status revisar CheleBot y acceso a miembros");
                } else {
                    println!("status {}", if c.live { "activo" } else { "simulación" });
                }
            }
            ServerMessage::MemberJoin(m) | ServerMessage::MemberUpdate(m) => state.member(c, m),
            ServerMessage::MemberLeave {
                guild_id,
                user_pubkey,
            }
            | ServerMessage::MemberRemove {
                guild_id,
                user_pubkey,
            } if guild_id == c.guild => {
                state.members.remove(&user_pubkey);
                if user_pubkey == c.chelebot {
                    state.target = false;
                    state.command = None;
                }
            }
            ServerMessage::GuildDelete { guild_id } if guild_id == c.guild => {
                return Err("guild".into());
            }
            ServerMessage::BotCommands(set) => state.commands(c, set),
            ServerMessage::MessageCreate(m)
                if m.channel_id == c.channel
                    && !m.author_bot
                    && requested(&m.content)
                    && state.allowed(c, &m.author.pubkey) =>
            {
                if last.is_some_and(|t: Instant| t.elapsed() < Duration::from_secs(5))
                    || pending
                        .as_ref()
                        .is_some_and(|p| p.3.elapsed() < Duration::from_secs(15))
                {
                    continue;
                }
                let Some(image) = m.image.filter(|s| media::is_image_address(s)) else {
                    continue;
                };
                let Some(name) = image.strip_prefix(media::SENTINEL) else {
                    continue;
                };
                last = Some(Instant::now());
                bot.send(&ClientMessage::FetchImagePreviews {
                    message_id: Some(m.id),
                    images: vec![name.into()],
                })
                .await?;
                pending = Some((m.id, name.into(), m.author.pubkey, Instant::now()));
            }
            ServerMessage::ImagePreviews {
                message_id: Some(mid),
                blobs,
            } if pending.as_ref().is_some_and(|p| p.0 == mid) => {
                let Some((_, name, author, t)) = pending.take() else {
                    continue;
                };
                if t.elapsed() > Duration::from_secs(15) || !state.allowed(c, &author) {
                    continue;
                }
                let [blob] = blobs.as_slice() else {
                    println!("status imagen denegada");
                    continue;
                };
                if blob.image != name {
                    continue;
                }
                let image_hash =
                    format!("image-{:x}", Sha256::digest(format!("{}:{name}", c.guild)));
                let Some(url) = picture::jpeg(&blob.data_url) else {
                    println!("status imagen inválida");
                    continue;
                };
                let report = timeout(Duration::from_secs(185), vision(url)).await?;
                let Some(plan) = report.and_then(|r| c.plan(r)) else {
                    println!("status revisar marcador o vínculos");
                    continue;
                };
                if plan.keys.is_empty() {
                    println!("status nadie debajo de 2000");
                    continue;
                }
                if !plan.keys.iter().all(|k| state.members.contains(k)) {
                    println!("status falta un miembro");
                    continue;
                }
                if !c.live {
                    println!("status simulación · {} candidatos", plan.keys.len());
                    continue;
                }
                let Some(cmd) = &state.command else {
                    println!("status falta Lechear");
                    continue;
                };
                let pinned = c.lechear.schema();
                let expected = plan::arguments(&pinned, plan.keys.clone());
                let Some(args) = plan::arguments(cmd, plan.keys) else {
                    println!("status comando incompatible o no habilitado");
                    continue;
                };
                if cmd.id != pinned.id || expected.as_ref() != Some(&args) {
                    println!("status cambiaron los parámetros");
                    continue;
                }
                match plan::reserve(dir, &image_hash)
                    .and_then(|_| plan::reserve(dir, &plan.fingerprint))
                {
                    Ok(()) => {}
                    Err(e) if e.kind() == io::ErrorKind::AlreadyExists => {
                        println!("status marcador repetido");
                        continue;
                    }
                    Err(e) => return Err(e.into()),
                }
                bot.invoke(None, c.guild, c.channel, &c.chelebot, &cmd.id, args)
                    .await?;
                println!("status enviado · sin confirmar");
            }
            ServerMessage::CommandResponse {
                bot_pubkey,
                channel_id,
                ..
            } if bot_pubkey == c.chelebot && channel_id == c.channel => {
                println!("status respuesta de CheleBot")
            }
            ServerMessage::Error { .. } => println!("status error del servidor"),
            _ => {}
        }
    }
}

#[tokio::main(flavor = "current_thread")]
async fn main() -> Result<()> {
    let action = std::env::args().nth(1).unwrap_or_default();
    let id = identity::load(action == "--init")?;
    if action == "--init" {
        println!("{}", id.pubkey());
        return Ok(());
    }
    if action == "--inspect" || action == "--directory" {
        let url = if action == "--directory" {
            io::stdin().lock().lines().next().ok_or("host")??
        } else {
            std::env::args().nth(2).ok_or("host")?
        };
        if gromi_protocol::parse_quic_share(&url).is_none() {
            return Err("QUIC".into());
        }
        let mut bot = Bot::connect(&url, &id, "Forjita").await?;
        if let Some(ServerMessage::Ready {
            guilds,
            channels,
            members,
            ..
        }) = bot.next_event().await
        {
            bot.register_manifest(&id, &manifest()).await?;
            if action == "--directory" {
                let mut rows = vec![];
                for g in guilds {
                    rows.push(("guild", g.id, g.id.to_string(), g.name));
                }
                for ch in channels.into_iter().filter(|c| c.kind == ChannelKind::Text) {
                    rows.push(("channel", ch.guild_id, ch.id.to_string(), ch.name));
                }
                for m in members {
                    rows.push((
                        if m.bot { "bot" } else { "person" },
                        m.guild_id,
                        m.user.pubkey,
                        m.user.username,
                    ));
                }
                tokio::time::sleep(Duration::from_secs(1)).await;
                println!("{}", serde_json::to_string(&rows)?);
                return Ok(());
            }
            for ch in channels {
                println!("{} {} {:?}", ch.guild_id, ch.id, ch.name);
            }
            for m in members {
                println!("{} {} {:?}", m.guild_id, m.user.pubkey, m.user.username);
            }
            tokio::time::sleep(Duration::from_secs(1)).await;
        }
        return Ok(());
    }
    if action != "--serve" {
        return Err("mode".into());
    }
    let cfg: Config = serde_json::from_slice(&std::fs::read("forjita.json")?)?;
    if !cfg.enabled || !cfg.valid() || gromi_protocol::parse_quic_share(&cfg.host).is_none() {
        return Err("config".into());
    }
    let (tx, mut rx) = tokio::sync::mpsc::channel(1);
    std::thread::spawn(move || {
        for line in io::stdin().lock().lines() {
            let Ok(line) = line else {
                break;
            };
            if tx.blocking_send(line).is_err() {
                break;
            }
        }
        std::process::exit(0);
    });
    let bot = timeout(
        Duration::from_secs(35),
        Bot::connect(&cfg.host, &id, "Forjita"),
    )
    .await??;
    run(bot, &id, &cfg, Path::new("reservas"), async |url| {
        println!("vision {url}");
        io::stdout().flush().ok()?;
        serde_json::from_str(&rx.recv().await?).ok()
    })
    .await
}

#[cfg(test)]
mod tests;
