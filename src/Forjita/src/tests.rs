use super::*;
use gromi_protocol::{ArgValue, CommandOption};
use gromi_server::livekit::LiveKitConfig;
use serde_json::json;
use tempfile::tempdir;

fn command() -> BotCommand {
    BotCommand::new("actual_id", "Lechear")
        .option(CommandOption::choice(
            "game",
            "Juego",
            &[("x", "Smash"), ("w", "Call of Duty")],
        ))
        .option(CommandOption::members("players", "¿A quién lechear?", 1, 7))
        .option(
            CommandOption::integer("n", "Cantidad de jugadores", 1, 8).shown_when("game", &["x"]),
        )
        .option(CommandOption::members("extra", "Pacifistas", 1, 5).optional())
        .option(CommandOption::members("winners", "Ganadores", 1, 5).optional())
        .option(CommandOption::integer("kills", "Kills totales del equipo", 1, 999).optional())
        .callable_by_apps()
}

fn cfg() -> Config {
    serde_json::from_value(
        json!({"host":"local","guild":Id::new_v4(),"channel":Id::new_v4(),
    "lechear":{"command":"actual_id","game":"game","cod":"w","members":"players"},"chelebot":"f".repeat(64),"callers":["a".repeat(64)],
    "players":[{"alias":"[X] Soto","key":"a".repeat(64)},{"alias":"Player","key":"b".repeat(64)}]}),
    )
    .unwrap()
}

fn report() -> Report {
    serde_json::from_value(
        json!({"players":[{"name":"[X] Soto","damage":1962},{"name":"Player","damage":1636},
    {"name":"Other","damage":2000}],"total":5598}),
    )
    .unwrap()
}

#[test]
fn strict_inputs() {
    let mut c = cfg();
    assert!(c.valid() && !c.live);
    assert!(requested("@Forjita lecheá"));
    assert!(!requested("hola @Forjita lechea"));
    let mut r = report();
    r.total += 1;
    assert!(c.plan(r).is_none());
    let mut r = report();
    r.players.swap(0, 1);
    let p = c.plan(r).unwrap();
    assert_eq!(p.keys.len(), 2);
    assert_eq!(p.fingerprint, c.plan(report()).unwrap().fingerprint);
    let d = tempdir().unwrap();
    plan::reserve(d.path(), &p.fingerprint).unwrap();
    assert_eq!(
        plan::reserve(d.path(), &p.fingerprint).unwrap_err().kind(),
        io::ErrorKind::AlreadyExists
    );
    c.players[1].key = c.players[0].key.clone();
    assert!(c.plan(report()).is_none());
    c.players[1].alias = "player2".into();
    assert!(c.plan(report()).is_none());
    c.players[1].alias = "[x] SOTO".into();
    assert!(!c.valid());
}

#[test]
fn incompatible_commands() {
    let keys = cfg().plan(report()).unwrap().keys;
    let mut cmd = command();
    cmd.callable_by_apps = false;
    assert!(plan::arguments(&cmd, keys.clone()).is_none());
    cmd = command().option(CommandOption::integer("x", "extra", 1, 2));
    assert!(plan::arguments(&cmd, keys).is_none());
}

async fn next(b: &mut Bot) -> ServerMessage {
    let e = timeout(Duration::from_secs(7), b.next_event())
        .await
        .unwrap()
        .unwrap();
    if let ServerMessage::Error { message } = e {
        panic!("{message}")
    }
    e
}

async fn analyze(jpeg: String) -> Option<Report> {
    assert!(jpeg.starts_with("data:image/jpeg;base64,"));
    let Some(exe) = std::env::var_os("FORJITA_TEST_READER") else {
        return Some(report());
    };
    use std::process::Stdio;
    use tokio::io::AsyncWriteExt;
    let mut child = tokio::process::Command::new(exe)
        .arg("--forjita-fixture")
        .stdin(Stdio::piped())
        .stdout(Stdio::piped())
        .kill_on_drop(true)
        .spawn()
        .unwrap();
    child
        .stdin
        .take()
        .unwrap()
        .write_all(jpeg.as_bytes())
        .await
        .unwrap();
    let output = child.wait_with_output().await.unwrap();
    assert!(output.status.success());
    let result: Report = serde_json::from_slice(&output.stdout).unwrap();
    assert_eq!(result.total, 5598);
    Some(result)
}

#[tokio::test]
async fn local_gateway() {
    let d = tempdir().unwrap();
    let config = gromi_server::ServerConfig {
        livekit: LiveKitConfig::from_env(d.path()),
        data_dir: d.path().into(),
        operators: Default::default(),
        identities: Default::default(),
        launch: Default::default(),
        admission: Default::default(),
    };
    let handle = gromi_server::spawn("127.0.0.1:0".parse().unwrap(), 100, config)
        .await
        .unwrap();
    let url = format!("ws://{}", handle.addr);
    let mut owner = Bot::connect_as_user(&url, &BotIdentity::generate(), "Owner")
        .await
        .unwrap();
    while !matches!(next(&mut owner).await, ServerMessage::Ready { .. }) {}
    owner
        .send(&ClientMessage::CreateGuild {
            name: "Private".into(),
            template: None,
        })
        .await
        .unwrap();
    let mut c = cfg();
    c.host = url.clone();
    loop {
        if let ServerMessage::GuildJoined {
            guild, channels, ..
        } = next(&mut owner).await
        {
            c.guild = guild.id;
            c.channel = channels
                .iter()
                .find(|ch| ch.kind == ChannelKind::Text)
                .unwrap()
                .id;
            break;
        }
    }
    let mut member = Bot::connect_as_user(&url, &BotIdentity::generate(), "Player")
        .await
        .unwrap();
    while !matches!(next(&mut member).await, ServerMessage::Ready { .. }) {}
    member
        .send(&ClientMessage::JoinGuild {
            guild_id: c.guild,
            accept: true,
            pow_nonce: None,
        })
        .await
        .unwrap();
    while !matches!(next(&mut member).await, ServerMessage::GuildJoined { .. }) {}
    c.callers = vec![owner.user.pubkey.clone()];
    c.players[0].key = owner.user.pubkey.clone();
    c.players[1].key = member.user.pubkey.clone();
    let id = BotIdentity::generate();
    let fake = BotIdentity::generate();
    c.chelebot = fake.pubkey().into();
    for (key, name, manifest) in [
        (id.pubkey(), "Forjita", Some(id.sign_manifest(&manifest()))),
        (fake.pubkey(), "Mock", None),
    ] {
        owner
            .send(&ClientMessage::InstallBot {
                guild_id: c.guild,
                bot_pubkey: key.into(),
                name: name.into(),
                permissions: vec![Permission::SendMessages],
                intents: vec![
                    Intent::GuildMessages,
                    Intent::MessageContent,
                    Intent::Members,
                ],
                manifest,
            })
            .await
            .unwrap();
        while !matches!(next(&mut owner).await,ServerMessage::GuildIntegrations{bots,..} if bots.iter().any(|b|b.bot_pubkey==key))
        {
        }
    }
    owner
        .send(&ClientMessage::SetAppCalls {
            guild_id: c.guild,
            bot_pubkey: id.pubkey().into(),
            may_call: vec![c.chelebot.clone()],
        })
        .await
        .unwrap();
    while !matches!(next(&mut owner).await,ServerMessage::GuildIntegrations{bots,..} if bots.iter().any(|b|b.bot_pubkey==id.pubkey()&&b.may_call.contains(&c.chelebot)))
    {
    }
    let mut mock = Bot::connect(&url, &fake, "Mock").await.unwrap();
    while !matches!(next(&mut mock).await, ServerMessage::Ready { .. }) {}
    mock.register_commands(vec![command()]).await.unwrap();
    while !matches!(next(&mut owner).await,ServerMessage::BotCommands(s) if s.bot_pubkey==c.chelebot)
    {
    }
    let message=ClientMessage::SendMessage{channel_id:c.channel,content:"@Forjita lecheá".into(),
        image:Some("data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=".into()),
        image_name:None,image_preview:None,reply_to:None,request_id:None};
    let path = d.path().join("claims");
    let sender = id.pubkey().to_owned();
    for stage in 0..3 {
        let bot = Bot::connect(&url, &id, "Forjita").await.unwrap();
        c.live = stage != 0;
        c.lechear = cfg().lechear;
        if !c.live {
            c.lechear.command.clear();
            c.lechear.game.clear();
            c.lechear.cod.clear();
            c.lechear.members.clear();
            c.live = true;
            assert!(!c.valid());
            c.live = false;
        }
        assert!(c.valid() && c.enabled);
        let (tx, mut rx) = tokio::sync::mpsc::unbounded_channel();
        let action = async {
            tokio::time::sleep(Duration::from_millis(200)).await;
            member.send(&message).await.unwrap();
            tokio::time::sleep(Duration::from_millis(250)).await;
            assert!(rx.try_recv().is_err());
            owner.send(&message).await.unwrap();
            timeout(Duration::from_secs(8), rx.recv())
                .await
                .unwrap()
                .unwrap();
            if stage == 1 {
                loop {
                    if let ServerMessage::CommandInvoked(inv) = next(&mut mock).await {
                        assert_eq!(inv.invoker.pubkey, sender);
                        assert_eq!(inv.command, "actual_id");
                        assert_eq!(inv.args.len(), 2);
                        assert_eq!(inv.args[0].value, ArgValue::Choice("w".into()));
                        assert_eq!(
                            inv.args[1].value,
                            ArgValue::Members(vec![
                                owner.user.pubkey.clone(),
                                member.user.pubkey.clone()
                            ])
                        );
                        break;
                    }
                }
            } else {
                assert!(
                    timeout(Duration::from_millis(400), async {
                        while !matches!(next(&mut mock).await, ServerMessage::CommandInvoked(_)) {}
                    })
                    .await
                    .is_err()
                );
                assert_eq!(path.exists(), stage == 2);
            }
        };
        tokio::select! {
            r=run(bot,&id,&c,&path,async |jpeg:String|{
                let result=analyze(jpeg).await;
                tx.send(()).unwrap();
                result
            })=>panic!("agent stopped: {r:?}"),
            _=action=>{}
        }
    }
    handle.abort();
}
