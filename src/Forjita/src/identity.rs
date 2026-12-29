use gromi_bot::BotIdentity;
use std::{
    fs,
    io::{self, Write},
    ptr::{null, null_mut},
};
use windows_sys::Win32::{Foundation::LocalFree, Security::Cryptography::*};

fn protect(mut bytes: Vec<u8>, encrypt: bool) -> io::Result<Vec<u8>> {
    let input = CRYPT_INTEGER_BLOB {
        cbData: bytes
            .len()
            .try_into()
            .map_err(|_| io::ErrorKind::InvalidData)?,
        pbData: bytes.as_mut_ptr(),
    };
    let mut out = CRYPT_INTEGER_BLOB {
        cbData: 0,
        pbData: null_mut(),
    };
    // DPAPI owns the result until LocalFree. Neither operation permits UI or machine-wide keys.
    unsafe {
        let ok = if encrypt {
            CryptProtectData(
                &input,
                null(),
                null(),
                null(),
                null(),
                CRYPTPROTECT_UI_FORBIDDEN,
                &mut out,
            )
        } else {
            CryptUnprotectData(
                &input,
                null_mut(),
                null(),
                null(),
                null(),
                CRYPTPROTECT_UI_FORBIDDEN,
                &mut out,
            )
        };
        if ok == 0 {
            return Err(io::Error::last_os_error());
        }
        let data = std::slice::from_raw_parts(out.pbData, out.cbData as usize).to_vec();
        LocalFree(out.pbData.cast());
        Ok(data)
    }
}

pub fn load(init: bool) -> io::Result<BotIdentity> {
    let path = "forjita.dpapi";
    if init && !std::path::Path::new(path).try_exists()? {
        let id = BotIdentity::generate();
        let data = protect(id.secret_base58().into_bytes(), true)?;
        let mut file = fs::File::create_new(path)?;
        file.write_all(&data)?;
        file.sync_all()?;
    }
    let data = protect(fs::read(path)?, false)?;
    BotIdentity::from_base58_secret(
        std::str::from_utf8(&data).map_err(|_| io::ErrorKind::InvalidData)?,
    )
    .map_err(|_| io::ErrorKind::InvalidData.into())
}
