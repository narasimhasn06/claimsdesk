using ClaimsDesk.Shared.Data;
using Microsoft.EntityFrameworkCore;
using ClaimsDesk.Shared.Security;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
namespace ClaimsDesk.Notifications.Api.Data;

public sealed class AlertSettings
{
    public int Id { get; set; } = 1;                  // always one row
    public bool Enabled { get; set; } = true;         // master switch for every alert email
    public bool ErrorAlerts { get; set; } = true;
    public int ThrottleMinutes { get; set; } = 15;    // at most one email per error type in this time
    public bool QueueAlerts { get; set; } = true;
    public int QueueMaxItems { get; set; } = 5;       // alert when MORE than this many documents...
    public int QueueMaxHours { get; set; } = 24;      // ...have waited longer than this
}

public sealed class AlertRecipient
{
    public int Id { get; set; }
    public string Email { get; set; } = "";
    public bool Enabled { get; set; } = true;
    public string AddedBy { get; set; } = "";
    public DateTime AddedAt { get; set; }
}

public sealed class AlertHistory
{
    public long Id { get; set; }
    public DateTime At { get; set; }
    public string Kind { get; set; } = "";            // Error, ReviewQueue, Test
    public string Key { get; set; } = "";             // what the throttle compares
    public string Subject { get; set; } = "";
    public int Recipients { get; set; }
    public string Result { get; set; } = "";          // Sent, Failed, No recipients
}

public sealed class ScanState
{
    public string Source { get; set; } = "";          // which service's error_log
    public long LastId { get; set; }                  // last row already looked at
}

public sealed record RecipientDto(int Id, string Email, bool Enabled, string AddedBy, DateTime AddedAt);

public sealed class PatientContact
{
    public int PatientId { get; set; }                  // same id as the Claims service's patient
    public string Phone { get; set; } = "";             // E.164 such as +919876543210, encrypted at rest
    public string PhoneHash { get; set; } = "";         // HMAC of Phone, to find a contact from an inbound text
    public string Channel { get; set; } = "sms";        // sms | whatsapp (Day 9) | none
    public bool OptedOut { get; set; }
    public DateTime? OptedOutAt { get; set; }
    public int? QuietStartHour { get; set; }            // 0-23 in the patient's time zone; messages wait until QuietEndHour
    public int? QuietEndHour { get; set; }
    public string TimeZone { get; set; } = "UTC";       // IANA id such as Asia/Kolkata or America/New_York
    public DateTime UpdatedAt { get; set; }
}

public sealed class OutboundMessage
{
    public long Id { get; set; }
    public DateTime CreatedAt { get; set; }
    public string EventKey { get; set; } = "";          // claimId:status:updated-at; one send per key and channel
    public string Kind { get; set; } = "";              // ClaimPaid, ClaimPartiallyPaid, ClaimDenied
    public string Channel { get; set; } = "";           // sms now, whatsapp on Day 9
    public int ClaimId { get; set; }
    public int PatientId { get; set; }
    public string Status { get; set; } = "";            // queued, sent, delivered, undelivered, failed, skipped
    public string? ProviderId { get; set; }             // Twilio's message SID
    public string? ErrorCode { get; set; }              // Twilio code, or why it was skipped (opted-out, no-contact)
    public DateTime? StatusAt { get; set; }
    public DateTime? SendAfter { get; set; }            // set while Status is "deferred" (quiet hours)
    public string? Body { get; set; }                   // the text, encrypted; kept only while deferred
}

public sealed class NotificationsDb(DbContextOptions<NotificationsDb> options, FieldCipher cipher) : DbContext(options)
{
    public DbSet<AlertSettings> Settings => Set<AlertSettings>();
    public DbSet<AlertRecipient> Recipients => Set<AlertRecipient>();
    public DbSet<AlertHistory> History => Set<AlertHistory>();
    public DbSet<ScanState> ScanStates => Set<ScanState>();
    public DbSet<PatientContact> Contacts => Set<PatientContact>();
    public DbSet<OutboundMessage> Messages => Set<OutboundMessage>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.HasDefaultSchema("notifications");
        b.AddOpsTables();

        b.Entity<AlertSettings>(e =>
        {
            e.ToTable("alert_settings");
            e.Property(x => x.Id).ValueGeneratedNever();
            e.HasData(new AlertSettings());
        });
        b.Entity<AlertRecipient>(e =>
        {
            e.ToTable("alert_recipients");
            e.Property(x => x.Email).HasMaxLength(254);
            e.HasIndex(x => x.Email).IsUnique();
            e.Property(x => x.AddedBy).HasMaxLength(254);
        });
        b.Entity<AlertHistory>(e =>
        {
            e.ToTable("alert_history");
            e.Property(x => x.Kind).HasMaxLength(20);
            e.Property(x => x.Key).HasMaxLength(200);
            e.Property(x => x.Subject).HasMaxLength(200);
            e.Property(x => x.Result).HasMaxLength(30);
            e.HasIndex(x => new { x.Kind, x.Key, x.At });
        });
        b.Entity<ScanState>(e =>
        {
            e.ToTable("scan_state");
            e.HasKey(x => x.Source);
            e.Property(x => x.Source).HasMaxLength(40);
        });

        var encrypted = new ValueConverter<string, string>(v => cipher.Encrypt(v), v => cipher.Decrypt(v));
        // Body can be null. EF Core never passes null into a converter, so the ! only quiets the compiler (CS8620).
        var encryptedOrNull = new ValueConverter<string?, string?>(v => cipher.Encrypt(v!), v => cipher.Decrypt(v!));

        b.Entity<PatientContact>(e =>
        {
            e.ToTable("patient_contacts");
            e.HasKey(x => x.PatientId);
            e.Property(x => x.PatientId).ValueGeneratedNever();
            e.Property(x => x.Phone).HasConversion(encrypted);
            e.Property(x => x.PhoneHash).HasMaxLength(64);
            e.HasIndex(x => x.PhoneHash);        // not unique: two patients may share a family phone
            e.Property(x => x.Channel).HasMaxLength(30);
            e.Property(x => x.TimeZone).HasMaxLength(64);
        });
        b.Entity<OutboundMessage>(e =>
        {
            e.ToTable("outbound_messages");
            e.Property(x => x.Kind).HasMaxLength(30);
            e.Property(x => x.Channel).HasMaxLength(30);
            e.Property(x => x.Status).HasMaxLength(30);
            e.Property(x => x.EventKey).HasMaxLength(100);
            e.Property(x => x.ProviderId).HasMaxLength(64);
            e.Property(x => x.ErrorCode).HasMaxLength(40);
            e.HasIndex(x => new { x.EventKey, x.Channel }).IsUnique();   // a retry cannot send twice
            e.HasIndex(x => x.ProviderId);
            e.Property(x => x.Body).HasConversion(encryptedOrNull);    // encrypted like the phone number
            e.HasIndex(x => new { x.Status, x.SendAfter });            // the worker looks for due messages
        });
    }
}