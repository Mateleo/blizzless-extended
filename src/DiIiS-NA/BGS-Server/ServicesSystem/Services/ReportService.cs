using System;
using System.Linq;
using bgs.protocol;
using bgs.protocol.report.v1;
using DiIiS_NA.Core.Logging;
using DiIiS_NA.Core.Storage;
using DiIiS_NA.Core.Storage.AccountDataBase.Entities;
using DiIiS_NA.LoginServer.AccountsSystem;
using DiIiS_NA.LoginServer.Base;
using Google.ProtocolBuffers;

namespace DiIiS_NA.LoginServer.ServicesSystem.Services
{
    [Service(serviceID: 0x3A, serviceName: "bnet.protocol.report.ReportService")]
    public class ReportService : bgs.protocol.report.v1.ReportService, IServerService
    {
        private static readonly Logger Logger = LogManager.CreateLogger();

        public override void SendReport(IRpcController controller, SendReportRequest request, Action<NoData> done)
        {
            var client = ((HandlerController)controller).Client;
            var report = request.HasReport ? request.Report : null;
            var reportType = report?.ReportType ?? "unknown";
            var attrs = report != null
                ? string.Join(", ", report.AttributeList.Select(a => $"{a.Name}={a.Value}"))
                : "";

            Logger.Info("Player report received from {0}: type={1} attrs=[{2}]",
                client?.Account?.BattleTagRaw ?? "unknown", reportType, attrs);

            SaveReport(client, reportType, report);
            done(NoData.DefaultInstance);
        }

        public override void SubmitReport(IRpcController controller, SubmitReportRequest request, Action<NoData> done)
        {
            var client = ((HandlerController)controller).Client;
            Logger.Info("SubmitReport received from {0}: agent={1}",
                client?.Account?.BattleTagRaw ?? "unknown",
                request.HasAgentId ? request.AgentId.Id.ToString() : "none");

            SaveReport(client, "submit_report", null);
            done(NoData.DefaultInstance);
        }

        private static void SaveReport(Battle.BattleClient client, string reportType, Report report)
        {
            try
            {
                var senderGa = client?.Account?.GameAccount;
                if (senderGa == null) return;

                DBGameAccount targetGa = null;
                string note = "";
                if (report != null)
                {
                    foreach (var attr in report.AttributeList)
                    {
                        if (attr.Name.Equals("ComplaintNote", StringComparison.OrdinalIgnoreCase) ||
                            attr.Name.Equals("description", StringComparison.OrdinalIgnoreCase) ||
                            attr.Name.Equals("complaint_note", StringComparison.OrdinalIgnoreCase) ||
                            attr.Name.Equals("note", StringComparison.OrdinalIgnoreCase))
                            note = attr.Value.StringValue ?? "";
                        else if (attr.Value.HasEntityIdValue && targetGa == null)
                            targetGa = GameAccountManager.GetAccountByPersistentID(attr.Value.EntityIdValue.Low)?.DBGameAccount;
                    }
                }

                DBSessions.SessionSave(new DBReport
                {
                    Type = reportType.Length > 64 ? reportType[..64] : reportType,
                    Sender = senderGa.DBGameAccount,
                    DBGameAccount = targetGa ?? senderGa.DBGameAccount,
                    DBToon = senderGa.CurrentToon?.DbToon,
                    Note = note
                });
            }
            catch (Exception e)
            {
                Logger.WarnException(e, "Failed to persist player report");
            }
        }
    }
}
