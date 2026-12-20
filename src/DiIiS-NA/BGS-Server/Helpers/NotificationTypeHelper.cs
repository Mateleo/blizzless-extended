using System;
using System.Collections.Generic;
using System.Text;

namespace DiIiS_NA.LoginServer.Helpers
{
	public static class NotificationTypeHelper
	{
		public static NotificationType GetNotificationType(this bgs.protocol.notification.v1.Notification notification)
		{
			switch (notification.Type)
			{
				case "WHISPER":
					return NotificationType.Whisper;
			}
			return NotificationType.Unknown;
		}

		public enum NotificationType
		{
			Unknown,
			Whisper
		}
	}
}
