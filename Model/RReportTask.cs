using System;
using System.Data.Entity;
using System.Data.Entity.Infrastructure;

namespace WeiGuiJiLuQuChong.Model.RReportTask
{
    public class RReportTaskEntities : DbContext
    {
        public RReportTaskEntities(string conn) : base(conn)
        {
            Database.SetInitializer<RReportTaskEntities>(null);
            ((IObjectContextAdapter)this).ObjectContext.CommandTimeout = 180;
        }
        protected override void OnModelCreating(DbModelBuilder modelBuilder)
        {
            modelBuilder.Conventions.Remove<System.Data.Entity.ModelConfiguration.Conventions.PluralizingTableNameConvention>();
        }
        public DbSet<EWork_TaskUpon> EWork_TaskUpon { get; set; }

    }

    public partial class EWork_TaskUpon
    {
        public int ID { get; set; }
        public int TaskID { get; set; }
        public string BussType { get; set; } // 库中 RecordTmp 是 bigint 类型，这里使用 string 类型的 BussType 来存储时间戳
    }
}
