use gromi_protocol::{ArgValue, BotCommand, CommandArg, Id, OptionKind, check_args, option_shown};
use serde::Deserialize;
use sha2::{Digest, Sha256};
use std::{collections::HashSet, fs, io, path::Path};

#[derive(Deserialize)]
#[serde(deny_unknown_fields)]
pub struct Config {
    #[serde(default = "enabled_default")]
    pub enabled: bool,
    pub host: String,
    pub guild: Id,
    pub channel: Id,
    pub chelebot: String,
    pub lechear: Contract,
    pub callers: Vec<String>,
    pub players: Vec<Player>,
    #[serde(default)]
    pub live: bool,
}

fn enabled_default() -> bool {
    true
}

#[derive(Deserialize)]
#[serde(deny_unknown_fields)]
pub struct Contract {
    pub command: String,
    pub game: String,
    pub cod: String,
    pub members: String,
}

impl Contract {
    pub fn schema(&self) -> BotCommand {
        use gromi_protocol::CommandOption;
        BotCommand::new(&self.command, "Lechear")
            .option(CommandOption::choice(
                &self.game,
                "Juego",
                &[(&self.cod, "Call of Duty")],
            ))
            .option(CommandOption::members(
                &self.members,
                "A quien lechear",
                1,
                8,
            ))
            .callable_by_apps()
    }
}

#[derive(Deserialize)]
#[serde(deny_unknown_fields)]
pub struct Player {
    pub alias: String,
    pub key: String,
}

#[derive(Deserialize)]
pub struct Report {
    pub players: Vec<Row>,
    pub total: u32,
}
#[derive(Deserialize)]
pub struct Row {
    name: String,
    damage: u32,
}

pub struct Plan {
    pub keys: Vec<String>,
    pub fingerprint: String,
}

fn normalize(s: &str) -> String {
    s.trim().to_lowercase()
}

impl Config {
    pub fn valid(&self) -> bool {
        let key = |s: &str| {
            s.len() == 64
                && s.bytes()
                    .all(|b| b.is_ascii_hexdigit() && !b.is_ascii_uppercase())
        };
        let mut seen = HashSet::new();
        (!self.live
            || ([
                &self.lechear.command,
                &self.lechear.game,
                &self.lechear.cod,
                &self.lechear.members,
            ]
            .iter()
            .all(|s| !s.trim().is_empty())
                && self.lechear.game != self.lechear.members))
            && key(&self.chelebot)
            && !self.callers.is_empty()
            && self.callers.iter().all(|s| key(s))
            && !self.players.is_empty()
            && self.players.iter().all(|p| {
                key(&p.key)
                    && !p.alias.trim().is_empty()
                    && !p.alias.contains(['?', '�', '@', '|'])
                    && !p.alias.chars().any(char::is_control)
                    && seen.insert(normalize(&p.alias))
            })
    }

    pub fn plan(&self, report: Report) -> Option<Plan> {
        if !(1..=8).contains(&report.players.len()) {
            return None;
        }
        let mut seen = HashSet::new();
        let mut rows = Vec::new();
        let mut keys = Vec::new();
        let mut total = 0u32;
        for row in report.players {
            let alias = normalize(&row.name);
            if alias.is_empty()
                || alias.contains(['?', '�', '@', '|'])
                || !seen.insert(alias.clone())
            {
                return None;
            }
            total = total.checked_add(row.damage)?;
            if row.damage < 2000 {
                let p = self.players.iter().find(|p| normalize(&p.alias) == alias)?;
                if keys.contains(&p.key) {
                    return None;
                }
                keys.push(p.key.clone());
            }
            rows.push((alias, row.damage));
        }
        if total != report.total {
            return None;
        }
        rows.sort();
        let fingerprint = format!(
            "{:x}",
            Sha256::digest(serde_json::to_vec(&(self.guild, rows)).ok()?)
        );
        Some(Plan { keys, fingerprint })
    }
}

pub fn arguments(cmd: &BotCommand, keys: Vec<String>) -> Option<Vec<CommandArg>> {
    if !cmd.callable_by_apps || !cmd.label.eq_ignore_ascii_case("Lechear") || keys.is_empty() {
        return None;
    }
    let mut args = vec![];
    let (mut game, mut targets) = (false, false);
    for o in &cmd.options {
        if !option_shown(o, &args) || !o.required {
            continue;
        }
        let label = normalize(&o.label).replace('é', "e");
        let value = match &o.kind {
            OptionKind::Choice { choices } if !game && label == "juego" => {
                let mut matches = choices
                    .iter()
                    .filter(|c| c.label.eq_ignore_ascii_case("Call of Duty"));
                let choice = matches.next()?;
                if matches.next().is_some() {
                    return None;
                }
                game = true;
                ArgValue::Choice(choice.value.clone())
            }
            OptionKind::Members { .. }
                if !targets && label.trim_matches(['¿', '?', ' ']) == "a quien lechear" =>
            {
                targets = true;
                ArgValue::Members(keys.clone())
            }
            _ => return None,
        };
        args.push(CommandArg {
            id: o.id.clone(),
            value,
        });
    }
    if !game || !targets {
        return None;
    }
    check_args(cmd, args).ok()
}

// A lost response is ambiguous. Reserve before sending and never retry automatically.
pub fn reserve(dir: &Path, hash: &str) -> io::Result<()> {
    fs::create_dir_all(dir)?;
    fs::File::create_new(dir.join(hash))?.sync_all()
}
