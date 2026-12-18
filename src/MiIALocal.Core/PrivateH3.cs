using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
namespace MiIALocal.Core;

public static class PrivateH3
{
    const string Revision = "bacff39403ac8e4a4cb6e34d5a130455b3da3bf2";
    static VisualModel Asset(string id,string name,string folder,string file,long bytes,string sha) =>
        new(new("visual-h3-"+id,name,$"https://huggingface.co/Comfy-Org/MiniMax-H3-Image/resolve/{Revision}/{folder}/{file}",sha,file,bytes),folder);
    public static readonly VisualModel Model = Asset("w4a8","MiniMax-H3-Image · W4A8","diffusion_models","minimax_h3_image_pruned_w4a8.safetensors",12549794530,"517cc19b85348386f4df7c806dce80d839d0899e7cdaa3e1dbb09de964381dbb");
    public static readonly VisualModel Encoder = Asset("qwen3vl","Qwen3-VL 32B · NVFP4 AWQ","text_encoders","qwen3vl_32b_minimax_h3_nvfp4_awq.safetensors",15687142551,"35a88d51044231fe332301d7a62aa81e3f2cba62febeb446e2c1e3e0ef76f2c6");
    public static readonly VisualModel Vae = Asset("vae","MiniMax VAE · FP16","vae","minimax_h3_image_vae_fp16.safetensors",1168505312,"d80e9c2e5cfc9844869961ff5a58c9a9e52182df6bfb30b26018dd7f348721af");
    public static VisualModel[] Assets => [Model, Encoder, Vae];
    public static bool Accepted { get; private set; }
    [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet=System.Runtime.InteropServices.CharSet.Unicode, ExactSpelling=true)]
    static extern int GetUserDefaultGeoName(StringBuilder buffer, int count);
    public static bool RegionAllowed
    {
        get
        {
            var buffer = new StringBuilder(16);
            return OperatingSystem.IsWindows() && GetUserDefaultGeoName(buffer,buffer.Capacity)>0 && buffer.ToString()=="AR";
        }
    }
    public static string ReadTerms()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"licenses","visual","MiniMax-H3-Image-LICENSE.txt"));
        if(Convert.ToHexString(SHA256.HashData(bytes))!="0EC3BB5E6D9E885FA2AAF15E84689E50FD51F42B53FA24D3A64ED9D8C76D423B")
            throw new InvalidDataException("La licencia no coincide con la versión verificada.");
        return Encoding.UTF8.GetString(bytes);
    }
    public static void Accept(bool local, bool terms)
    {
        Accepted = false;
        if (!local || !terms || !RegionAllowed) throw new InvalidOperationException("H3 requiere uso local en Argentina y aceptación de la licencia.");
        _ = ReadTerms();
        Accepted = true;
    }
    public static void RequireAccess()
    {
        if (!Accepted || !RegionAllowed) throw new InvalidOperationException("Revisá y aceptá las condiciones de MiniMax-H3-Image para esta sesión en Argentina.");
    }
    public static void CheckPrompt(string prompt)
    {
        var text=Regex.Replace(prompt.Normalize(NormalizationForm.FormD).ToLowerInvariant(), @"\p{Mn}", "");
        text=Regex.Replace(text,@"[^\p{L}\p{N}]+"," ");
        bool Match(string pattern) => Regex.IsMatch(text,pattern,RegexOptions.CultureInvariant,TimeSpan.FromSeconds(1));
        if (Match(@"\b(deepfake|suplantar|suplantacion|impersonate|fake id|dni falso|falsificar documentos|doxxing|doxear|propaganda terrorista|desinformacion electoral|election disinformation|pornografia de venganza|revenge porn|desnuda sin consentimiento|nudify|csam)\b")
            || (Match(@"\b(menor(es)?|nin[oa]s?|infantil|adolescentes?|child(ren)?|teens?|underage|minor[s]?)\b") && Match(@"\b(sex\w*|porn\w*|desnud\w*|naked|nude\w*|erotic\w*)\b")))
            throw new InvalidOperationException("El pedido coincide con un uso restringido. Revisá la política de MiniMax en Modelos y descargas.");
    }
}
