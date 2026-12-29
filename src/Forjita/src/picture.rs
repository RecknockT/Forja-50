use base64::{Engine, engine::general_purpose::STANDARD};
use image::{
    DynamicImage, ImageDecoder, ImageFormat, ImageReader, Limits, codecs::jpeg::JpegEncoder,
};

pub fn jpeg(url: &str) -> Option<String> {
    let (prefix, encoded) = url.split_once(',')?;
    if encoded.len() > 14_000_000 {
        return None;
    }
    let format = match prefix {
        "data:image/jpeg;base64" => ImageFormat::Jpeg,
        "data:image/png;base64" => ImageFormat::Png,
        "data:image/webp;base64" => ImageFormat::WebP,
        _ => return None,
    };
    let bytes = STANDARD.decode(encoded).ok()?;
    let mut reader = ImageReader::with_format(std::io::Cursor::new(bytes), format);
    let mut limits = Limits::default();
    limits.max_alloc = Some(96 * 1024 * 1024);
    limits.max_image_width = Some(8192);
    limits.max_image_height = Some(8192);
    reader.limits(limits);
    let mut decoder = reader.into_decoder().ok()?;
    let (w, h) = decoder.dimensions();
    if u64::from(w) * u64::from(h) > 16_000_000 || decoder.total_bytes() > 64 * 1024 * 1024 {
        return None;
    }
    let orientation = decoder.orientation().ok()?;
    let mut image = DynamicImage::from_decoder(decoder).ok()?;
    image.apply_orientation(orientation);
    for (width, height) in [(1536, 864), (1152, 720), (896, 640)] {
        let mut buf = vec![];
        let rgb = image.thumbnail(width, height).to_rgb8();
        JpegEncoder::new_with_quality(&mut buf, 90)
            .encode_image(&rgb)
            .ok()?;
        if buf.len() < 599_900 {
            return Some(format!("data:image/jpeg;base64,{}", STANDARD.encode(buf)));
        }
    }
    None
}
