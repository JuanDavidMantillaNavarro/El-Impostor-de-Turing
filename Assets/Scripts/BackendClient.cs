using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

[Serializable] public class ChannelInfo { public string id; public string label; public bool writable; }
[Serializable] public class MessageInfo { public int seq; public string channel; public string who; public string text; public double ts; }
[Serializable] public class ChannelKind { public string id; public string kind; }
[Serializable] public class ResultInfo { public bool correct; public string voted; public string human_channel; public List<ChannelKind> channels; }
[Serializable] public class RoomState
{
    public string phase;
    public double server_now;
    public int players;
    public string role;
    public List<ChannelInfo> channels;
    public List<MessageInfo> messages;
    public int last_seq;
    public ResultInfo result;
    public double start_at;
    public double debate_ends_at;
    public double vote_ends_at;
}

public static class BackendClient
{
#if UNITY_WEBGL && !UNITY_EDITOR
    public const string BaseUrl = "/api";
#else
    public const string BaseUrl = "https://sg-backend.tailbc8180.ts.net";
#endif

    private static string _room;
    public static void SetRoom(string c) { _room = c; }
    public static string RoomCode() { return _room; }
    public static string Token { get; private set; }
    public static string Username { get; private set; }
    public static bool LoggedIn => !string.IsNullOrEmpty(Token);

    public static void CerrarSesion() { Token = null; Username = null; }

    [Serializable] private class Creds { public string username; public string password; }
    [Serializable] private class TokenResp { public string token; public string username; }
    [Serializable] private class CodeResp { public string code; }
    [Serializable] private class MsgReq { public string channel; public string text; }
    [Serializable] private class VoteReq { public string channel; }
    [Serializable] private class Err { public string detail; }

    private static IEnumerator Enviar(string metodo, string ruta, string json,
                                      Action<string> ok, Action<string> err)
    {
        using (var req = new UnityWebRequest(BaseUrl + ruta, metodo))
        {
            if (json != null)
            {
                req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(json));
                req.SetRequestHeader("Content-Type", "application/json");
            }
            req.downloadHandler = new DownloadHandlerBuffer();
            if (LoggedIn) req.SetRequestHeader("Authorization", "Bearer " + Token);
            req.timeout = 30;

            yield return req.SendWebRequest();

            if (req.result == UnityWebRequest.Result.Success)
                ok?.Invoke(req.downloadHandler.text);
            else
                err?.Invoke(MensajeError(req));
        }
    }

    private static string MensajeError(UnityWebRequest req)
    {
        long code = req.responseCode;
        if (code == 0) return "0 No se pudo conectar con el servidor";
        string detalle = "";
        try { detalle = JsonUtility.FromJson<Err>(req.downloadHandler.text).detail; } catch { }
        if (string.IsNullOrEmpty(detalle)) detalle = "Datos inválidos";
        return code + " " + detalle;
    }

    public static IEnumerator Registrar(string user, string pass, Action ok, Action<string> err)
    {
        string json = JsonUtility.ToJson(new Creds { username = user, password = pass });
        yield return Enviar("POST", "/auth/register", json, _ => ok?.Invoke(), err);
    }

    public static IEnumerator Login(string user, string pass, Action ok, Action<string> err)
    {
        string json = JsonUtility.ToJson(new Creds { username = user, password = pass });
        yield return Enviar("POST", "/auth/login", json, txt =>
        {
            var r = JsonUtility.FromJson<TokenResp>(txt);
            Token = r.token; Username = r.username;
            ok?.Invoke();
        }, err);
    }

    public static IEnumerator CrearSala(Action<string> ok, Action<string> err)
    {
        yield return Enviar("POST", "/rooms", null,
            txt => ok?.Invoke(JsonUtility.FromJson<CodeResp>(txt).code), err);
    }

    public static IEnumerator Unirse(string codigo, Action ok, Action<string> err)
    {
        yield return Enviar("POST", $"/rooms/{codigo}/join", null, _ => ok?.Invoke(), err);
    }

    public static IEnumerator GetState(string codigo, int since, Action<RoomState> ok, Action<string> err)
    {
        yield return Enviar("GET", $"/rooms/{codigo}/state?since={since}", null,
            txt => ok?.Invoke(JsonUtility.FromJson<RoomState>(txt)), err);
    }

    public static IEnumerator EnviarMensaje(string codigo, string canal, string texto,
                                            Action ok, Action<string> err)
    {
        string json = JsonUtility.ToJson(new MsgReq { channel = canal, text = texto });
        yield return Enviar("POST", $"/rooms/{codigo}/messages", json, _ => ok?.Invoke(), err);
    }

    public static IEnumerator Votar(string codigo, string canal, Action ok, Action<string> err)
    {
        string json = JsonUtility.ToJson(new VoteReq { channel = canal });
        yield return Enviar("POST", $"/rooms/{codigo}/vote", json, _ => ok?.Invoke(), err);
    }
}