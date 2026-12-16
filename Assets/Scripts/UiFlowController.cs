using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class UIFlowController : MonoBehaviour
{
    [Header("Pantallas y Modales")]
    public GameObject screen00Auth;
    public GameObject screen01Login;          // ahora es el lobby
    public GameObject modal02SalaEspera;
    public GameObject modal03Roles;
    public GameObject screen04InGameDetective;
    public GameObject screen05InGameImpostor;
    public GameObject modal06Veredicto;

    [Header("Acceso")]
    public TMP_InputField inputUsuario;
    public TMP_InputField inputClave;
    public TextMeshProUGUI txtEstadoAuth;

    [Header("Lobby y textos")]
    public TMP_InputField inputCodigoSala;
    public TextMeshProUGUI txtEstadoLobby;
    public TextMeshProUGUI txtCodigoSala;     // en la sala de espera
    public TextMeshProUGUI txtRolAsignado;
    public TextMeshProUGUI txtResultado;      // en el veredicto

    [Header("Reloj y acusación")]
    public TextMeshProUGUI txtTemporizadorDetective;
    public TextMeshProUGUI txtTemporizadorImpostor;
    public Button btnAcusar;

    [Header("Chats")]
    public ChatSimulador chatDetective;
    public ChatSimulador chatImpostor;

    public float pollSegundos = 1.5f;

    private static readonly Color32 Verde = new Color32(0, 255, 102, 255);
    private static readonly Color32 Ambar = new Color32(255, 176, 0, 255);

    private Coroutine poll;
    private string codigo, rol, ultimaFase = "";
    private int ultimoSeq;
    private bool configurado, terminado, votado, pollAhora, salirPoll;
    private double offset, debateEnds, voteEnds;
    private ChatSimulador chatActual;

    void Start()
    {
        if (BackendClient.LoggedIn) MostrarSolo(screen01Login);
        else MostrarSolo(screen00Auth);
    }

    // ---------------- ACCESO ----------------
    public void AlOprimirEntrar() { StartCoroutine(HacerAuth(false)); }
    public void AlOprimirRegistrar() { StartCoroutine(HacerAuth(true)); }

    private IEnumerator HacerAuth(bool registrar)
    {
        string u = inputUsuario.text.Trim();
        string p = inputClave.text;
        if (u.Length < 3 || p.Length < 8)
        {
            Texto(txtEstadoAuth, "Usuario de 3 a 20 caracteres y clave de mínimo 8.");
            yield break;
        }
        Texto(txtEstadoAuth, "Conectando...");

        if (registrar)
        {
            string errReg = null;
            bool okReg = false;
            yield return StartCoroutine(BackendClient.Registrar(u, p, () => okReg = true, e => errReg = e));
            if (!okReg) { Texto(txtEstadoAuth, errReg); yield break; }
        }

        string errLogin = null;
        bool okLogin = false;
        yield return StartCoroutine(BackendClient.Login(u, p, () => okLogin = true, e => errLogin = e));
        if (!okLogin) { Texto(txtEstadoAuth, errLogin); yield break; }

        inputClave.text = "";
        Texto(txtEstadoAuth, "");
        Texto(txtEstadoLobby, "Sesión: " + BackendClient.Username);
        MostrarSolo(screen01Login);
    }

    public void AlOprimirCerrarSesion()
    {
        DetenerPoll();
        BackendClient.CerrarSesion();
        MostrarSolo(screen00Auth);
    }

    // ---------------- LOBBY ----------------
    public void AlOprimirCrearSala() { StartCoroutine(CrearSala()); }

    private IEnumerator CrearSala()
    {
        string cod = null, err = null;
        Texto(txtEstadoLobby, "Creando sala...");
        yield return StartCoroutine(BackendClient.CrearSala(c => cod = c, e => err = e));
        if (cod == null) { ManejarError(err, txtEstadoLobby); yield break; }
        IniciarPartida(cod);
    }

    public void AlOprimirUnirse() { StartCoroutine(Unirse()); }

    private IEnumerator Unirse()
    {
        string cod = inputCodigoSala.text.Trim().ToUpper();
        if (cod.Length == 0) { Texto(txtEstadoLobby, "Escribe el código de la sala."); yield break; }
        string err = null; bool ok = false;
        Texto(txtEstadoLobby, "Uniéndose...");
        yield return StartCoroutine(BackendClient.Unirse(cod, () => ok = true, e => err = e));
        if (!ok) { ManejarError(err, txtEstadoLobby); yield break; }
        IniciarPartida(cod);
    }

    private void IniciarPartida(string cod)
    {
        DetenerPoll();
        codigo = cod;
        BackendClient.SetRoom(cod);
        ultimoSeq = 0; ultimaFase = ""; rol = null;
        configurado = terminado = votado = pollAhora = salirPoll = false;
        Texto(txtCodigoSala, "CÓDIGO: " + cod);
        MostrarSolo(modal02SalaEspera);
        poll = StartCoroutine(PollLoop());
    }

    // ---------------- POLLING ----------------
    public void PollAhora() { pollAhora = true; }

    private IEnumerator PollLoop()
    {
        while (!terminado && !salirPoll)
        {
            yield return StartCoroutine(Consultar());
            if (terminado || salirPoll) yield break;
            float t = 0f;
            while (t < pollSegundos && !pollAhora) { t += Time.deltaTime; yield return null; }
            pollAhora = false;
        }
    }

    private IEnumerator Consultar()
    {
        RoomState s = null; string err = null;
        yield return StartCoroutine(BackendClient.GetState(codigo, ultimoSeq, r => s = r, e => err = e));

        if (s == null)
        {
            if (err != null && err.StartsWith("401"))
            {
                salirPoll = true;
                BackendClient.CerrarSesion();
                MostrarSolo(screen00Auth);
                Texto(txtEstadoAuth, "Tu sesión expiró. Entra de nuevo.");
            }
            else if (err != null && (err.StartsWith("404") || err.StartsWith("403")))
            {
                salirPoll = true;
                MostrarSolo(screen01Login);
                Texto(txtEstadoLobby, "La sala ya no existe.");
            }
            yield break;   // otros errores: se reintenta en el siguiente ciclo
        }
        Aplicar(s);
    }

    private void Aplicar(RoomState s)
    {
        offset = s.server_now - NowUnix();
        debateEnds = s.debate_ends_at;
        voteEnds = s.vote_ends_at;

        switch (s.phase)
        {
            case "waiting":
                if (ultimaFase != "waiting") MostrarSolo(modal02SalaEspera);
                break;

            case "roles":
                if (ultimaFase != "roles")
                {
                    rol = s.role;
                    bool det = rol == "detective";
                    txtRolAsignado.text = det ? "DETECTIVE" : "IMPOSTOR";
                    txtRolAsignado.color = det ? Verde : Ambar;
                    MostrarSolo(modal03Roles);
                }
                break;

            case "debate":
            case "voting":
            case "finished":
                if (!configurado && s.phase != "finished")
                {
                    rol = s.role;
                    bool det = rol == "detective";
                    chatActual = det ? chatDetective : chatImpostor;
                    chatActual.Configurar(s.channels);
                    MostrarSolo(det ? screen04InGameDetective : screen05InGameImpostor);
                    configurado = true;
                }
                if (chatActual != null)
                    foreach (var m in s.messages) chatActual.AgregarMensaje(m);
                ultimoSeq = s.last_seq;

                if (s.phase == "finished") { MostrarVeredicto(s.result); terminado = true; }
                break;
        }
        ultimaFase = s.phase;
    }

    // ---------------- RELOJ ----------------
    void Update()
    {
        if (!configurado || terminado) return;

        double ahora = NowUnix() + offset;
        if (ahora < debateEnds) PintarReloj(debateEnds - ahora, false);
        else PintarReloj(voteEnds - ahora, true);

        if (btnAcusar != null) btnAcusar.interactable = rol == "detective" && !votado;
    }

    private void PintarReloj(double segundos, bool votacion)
    {
        int total = Mathf.Max(0, Mathf.CeilToInt((float)segundos));
        string txt = (votacion ? "VOTACIÓN: " : "TIEMPO: ") + $"{total / 60:00}:{total % 60:00}";
        Color32 col = votacion ? Ambar : Verde;
        if (txtTemporizadorDetective != null) { txtTemporizadorDetective.text = txt; txtTemporizadorDetective.color = col; }
        if (txtTemporizadorImpostor != null) { txtTemporizadorImpostor.text = txt; txtTemporizadorImpostor.color = col; }
    }

    // ---------------- ACUSAR ----------------
    // Acusa al canal que el detective está viendo en pantalla
    public void AlOprimirAcusar()
    {
        if (rol != "detective" || votado || chatActual == null) return;
        string canal = chatActual.CanalActualId;
        if (canal == null) return;
        votado = true;
        if (btnAcusar != null) btnAcusar.interactable = false;
        StartCoroutine(BackendClient.Votar(codigo, canal,
            () => PollAhora(),
            e => { votado = false; Debug.LogWarning("Voto rechazado: " + e); }));
    }

    private void MostrarVeredicto(ResultInfo r)
    {
        string humano = "?";
        if (r != null && r.channels != null)
            foreach (var c in r.channels) if (c.kind == "human") humano = c.id;

        string txt;
        bool sinVoto = r == null || string.IsNullOrEmpty(r.voted);
        if (sinVoto) txt = "TIEMPO AGOTADO\nEl detective no acusó a nadie.\nEl humano era el sujeto " + humano + ".";
        else if (rol == "detective") txt = r.correct
            ? "¡ACERTASTE!\nEl humano era el sujeto " + humano + "."
            : "FALLASTE\nEl humano era el sujeto " + humano + ".";
        else txt = r.correct
            ? "EL DETECTIVE TE DESCUBRIÓ"
            : "ENGAÑASTE AL DETECTIVE";

        if (txtResultado != null) txtResultado.text = txt;
        MostrarSolo(modal06Veredicto);
    }

    // ---------------- SALIDAS ----------------
    public void AlOprimirCancelarEspera()
    {
        DetenerPoll();
        MostrarSolo(screen01Login);
    }

    public void AlOprimirVolverAJugar()
    {
        DetenerPoll();
        if (inputCodigoSala != null) inputCodigoSala.text = "";
        Texto(txtEstadoLobby, "Sesión: " + BackendClient.Username);
        MostrarSolo(screen01Login);
    }

    private void DetenerPoll()
    {
        salirPoll = true;
        if (poll != null) StopCoroutine(poll);
        poll = null;
    }

    // ---------------- UTILIDADES ----------------
    private void ManejarError(string err, TextMeshProUGUI destino)
    {
        if (err != null && err.StartsWith("401"))
        {
            BackendClient.CerrarSesion();
            MostrarSolo(screen00Auth);
            Texto(txtEstadoAuth, "Tu sesión expiró. Entra de nuevo.");
            return;
        }
        Texto(destino, err);
    }

    private static void Texto(TextMeshProUGUI t, string s) { if (t != null) t.text = s; }
    private static double NowUnix() { return DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0; }

    private void MostrarSolo(GameObject activa)
    {
        GameObject[] todas = { screen00Auth, screen01Login, modal02SalaEspera, modal03Roles,
                               screen04InGameDetective, screen05InGameImpostor, modal06Veredicto };
        foreach (var g in todas) if (g != null) g.SetActive(false);
        if (activa != null) activa.SetActive(true);
    }
}