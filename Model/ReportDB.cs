using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations.Schema;
using System.Data.Entity;
using System.Data.Entity.Infrastructure;
using WeiGuiJiLuQuChong.Model.FCDB_HF;

namespace WeiGuiJiLuQuChong.Model.ReportDB
{
    public class ReportDBEntities : DbContext
    {
        public ReportDBEntities(string conn)
            : base(conn)
        {
            Database.SetInitializer<ReportDBEntities>(null);
            ((IObjectContextAdapter)this).ObjectContext.CommandTimeout = 180;
        }
        protected override void OnModelCreating(DbModelBuilder modelBuilder)
        {
            modelBuilder.Conventions.Remove<System.Data.Entity.ModelConfiguration.Conventions.PluralizingTableNameConvention>();
        }
        public DbSet<Mid_CgRecEvent_DupRmv> Mid_CgRecEvent_DupRmv { get; set; }
    }

    public partial class Mid_CgRecEvent_DupRmv
    {
        public int ID { get; set; }
        public string SourceTable { get; set; }
        public Nullable<int> SourceID { get; set; }
        public Nullable<int> EventCode { get; set; }
        public Nullable<int> IsDuprmv { get; set; }
        public string SourceGuid { get; set; }
        public string DuplicateID { get; set; }
        public string DuplicateRule { get; set; }
        public Nullable<int> State { get; set; }       
    }

    public partial class Record
    {
        public CgRec CgRec { get; set; }                      // 违规记录
        public List<CgRecParty> CgRecParties { get; set; }    // 当事人
        public string DuplicateRule { get; set; }             // 重复规则
        public bool IsRemoved { get; set; } = false;          // 是否删除，默认为 false

        public Record (CgRec cgRec, List<CgRecParty> cgRecParties, string duplicateRule)
        { 
            CgRec = cgRec;
            CgRecParties = cgRecParties;
            DuplicateRule = duplicateRule;
        }
    }

}
